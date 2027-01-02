using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Host.Netplay;
using FiveDo.Host.Netplay.Lobby;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Lobby.Protocol;
using FiveDo.Machine;
using FiveDo.Storage;

namespace FiveDo.Cli;

internal static class NetplayCommand
{
    public static int Run(string[] args)
    {
        return RunAsync(args).GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync(string[] args)
    {
        NetplayCliOptions options = NetplayCliOptions.Parse(args);
        byte[] bios1 = File.ReadAllBytes(options.BiosPath);
        byte[] bios2 = options.Bios2Path is null ? [] : File.ReadAllBytes(options.Bios2Path);
        EmulationProfile profile = options.Profile switch
        {
            "accuracy" => EmulationProfile.Accuracy,
            "performance" => EmulationProfile.Performance,
            _ => EmulationProfile.Compatible,
        };
        EmulatorTuning tuning = EmulationProfiles.Apply(profile) with
        {
            HighResolution = options.HighResolution || options.TrueHighResolution,
            TrueHighResolution = options.TrueHighResolution,
        };
        string discId;
        string discContentHash;
        using (IDiscSource disc = DiscImageFactory.Open(options.DiscPath, logger: Program.Logger))
        {
            discId = GameId.Compute(disc);
            discContentHash = DiscContentHash.Compute(disc);
        }

        ulong contentHash = NetplayContentHash.Compute(bios1, bios2, discId, discContentHash, tuning);
        Func<long, ControllerState> localInput = LoadInputScript(options.InputScriptPath);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        NetplayRunResult result = string.Equals(options.Mode, "host", StringComparison.Ordinal)
            ? await RunHostAsync(options, bios1, bios2, tuning, discId, contentHash, localInput)
                .ConfigureAwait(false)
            : await RunJoinAsync(options, bios1, bios2, tuning, discId, contentHash, localInput)
                .ConfigureAwait(false);
        clock.Stop();

        var report = new CliNetplayResult(
            result.Ok,
            options.Mode,
            options.Host ?? string.Empty,
            result.Port,
            result.Frames,
            result.StartFrame,
            FormattableString.Invariant($"0x{result.SessionId:X16}"),
            FormattableString.Invariant($"0x{contentHash:X16}"),
            result.FinalFrameHash,
            result.FinalAudioHash,
            result.Reconnects,
            result.BytesSent,
            result.BytesReceived,
            clock.Elapsed.TotalSeconds,
            result.Failure,
            result.Lobby,
            result.RoomCode,
            result.Transport,
            result.InputDelay);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, CliJsonContext.Default.CliNetplayResult));
        }
        else
        {
            Console.WriteLine($"role:       {options.Mode}");
            if (!string.IsNullOrEmpty(result.Lobby))
            {
                Console.WriteLine($"lobby:      {result.Lobby}");
                Console.WriteLine($"room:       {result.RoomCode}");
                Console.WriteLine($"path:       {result.Transport}");
            }
            else if (string.Equals(options.Mode, "join", StringComparison.Ordinal))
            {
                Console.WriteLine($"host:       {options.Host}:{result.Port}");
            }
            else
            {
                Console.WriteLine($"port:       {result.Port}");
            }

            Console.WriteLine($"frames:     {result.Frames}");
            Console.WriteLine($"start:      {result.StartFrame}");
            Console.WriteLine($"session:    {report.SessionId}");
            Console.WriteLine($"delay:      {result.InputDelay}");
            Console.WriteLine($"hash:       0x{result.FinalFrameHash:X8}");
            Console.WriteLine($"audio:      0x{result.FinalAudioHash:X8}");
            Console.WriteLine($"reconnects: {result.Reconnects}");
            Console.WriteLine($"traffic:    {result.BytesSent + result.BytesReceived:N0} bytes");
            if (result.Failure is not null)
            {
                Console.WriteLine($"failure:    {result.Failure}");
            }

            Console.WriteLine(result.Ok ? "result:     PASS" : "result:     FAIL");
        }

        return result.Ok ? 0 : 1;
    }

    private static async Task<NetplayRunResult> RunHostAsync(
        NetplayCliOptions options,
        byte[] bios1,
        byte[] bios2,
        EmulatorTuning tuning,
        string discId,
        ulong contentHash,
        Func<long, ControllerState> localInput)
    {
        int playerCount = options.Players;
        int spectatorCount = options.Spectators;
        if (playerCount is < 2 or > NetplayOptions.MaximumPlayerCount)
        {
            return FailedResult(options, "Netplay --players must be between 2 and 4.");
        }

        if (spectatorCount is < 0 or > LobbyProtocol.MaximumSpectatorSlots)
        {
            return FailedResult(options, "Netplay --spectators must be between 0 and 2.");
        }

        using var stop = new CancellationTokenSource();
        using LobbyApiClient? lobbyClient = CreateLobbyClient(options);
        CreateRoomResponse? lobbyRoom = null;
        string? setupFailure = null;
        if (lobbyClient is not null)
        {
            try
            {
                lobbyRoom = await lobbyClient
                    .CreateRoomAsync(
                        new CreateRoomRequest
                        {
                            Emulator = LobbyProtocol.Emulator5Do,
                            ProtocolVersion = LobbyProtocol.Version,
                            ContentId = discId,
                            ContentHash = FormatContentHash(contentHash),
                            DisplayName = options.LobbyName,
                            MaxPlayers = playerCount,
                            MaxSpectators = spectatorCount,
                        },
                        stop.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is LobbyApiException
                or HttpRequestException
                or TaskCanceledException
                or ArgumentException)
            {
                setupFailure = $"Lobby room creation failed: {exception.Message}";
            }
        }

        if (setupFailure is not null)
        {
            return FailedResult(options, setupFailure);
        }

        if (lobbyRoom is null && (playerCount != 2 || spectatorCount != 0))
        {
            return FailedResult(options, "Three/four-player and spectator sessions require --lobby.");
        }

        try
        {
            int expectedLeaves = (playerCount - 1) + spectatorCount;
            LobbyNetplaySession? lobbySession = null;
            if (lobbyRoom is not null)
            {
                if (lobbyRoom.Room.ControlRelay.Port == 0)
                {
                    return FailedResult(
                        options,
                        "The lobby did not allocate a TCP control relay.",
                        roomCode: lobbyRoom.Room.JoinCode);
                }

                try
                {
                    lobbySession = LobbyNetplaySession.ForHost(
                        lobbyClient!.BaseUri,
                        lobbyRoom,
                        options.LobbyMode,
                        TimeSpan.FromSeconds(options.LobbyDirectTimeoutSeconds),
                        options.AllowInsecureLobby);
                }
                catch (Exception exception) when (exception is FormatException or ArgumentException)
                {
                    return FailedResult(
                        options,
                        $"Lobby room data is invalid: {exception.Message}",
                        roomCode: lobbyRoom.Room.JoinCode);
                }
            }

            using var listener = new NetplayControlListener(lobbyRoom is null ? options.Port : 0);
            int port = lobbyRoom?.Room.ControlRelay.Port ?? listener.LocalEndPoint.Port;
            using IDiscSource disc = DiscImageFactory.Open(options.DiscPath, logger: Program.Logger);
            FiveDoMachine machine = CreateMachine(bios1, bios2, disc, tuning);
            ulong sessionId = CreateSessionId();
            var totalFrames = 0L;
            var reconnects = 0;
            var bytesSent = 0L;
            var bytesReceived = 0L;
            var lastFrame = 0L;
            var initialStartFrame = -1L;
            var lastHash = 0u;
            var lastAudioHash = 0u;
            var transport = "direct";
            var sessionDelay = options.InputDelay;
            string? failure = null;
            using var chat = new CliChatRelay();
            if (lobbyRoom is null)
            {
                Console.Error.WriteLine($"5DO netplay host listening on TCP/UDP port {port}.");
            }
            else
            {
                string target = playerCount == 2 && spectatorCount == 0
                    ? "share the join code with player 2."
                    : $"share the join code; waiting for {playerCount - 1} player(s)"
                        + (spectatorCount > 0 ? $" and {spectatorCount} spectator(s)." : ".");
                Console.Error.WriteLine($"5DO netplay lobby: room {lobbyRoom.Room.JoinCode}; {target}");
            }

            while (totalFrames < options.Frames)
            {
                NetplayControlChannel[] controls;
                try
                {
                    using var accept = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    accept.CancelAfter(ControlTimeout(options));
                    controls = await ConnectHostControlsAsync(
                            listener,
                            lobbyRoom,
                            lobbySession,
                            expectedLeaves,
                            options,
                            accept.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    failure = "Timed out waiting for joining peers.";
                    break;
                }
                catch (Exception exception) when (exception is SocketException
                    or IOException
                    or InvalidDataException
                    or ArgumentException)
                {
                    failure = $"Could not connect to the lobby control relay: {exception.Message}";
                    break;
                }

                var leaves = new List<HostLeafControl>();
                byte[] playerDelays = new byte[playerCount];
                using var controlDeadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                controlDeadline.CancelAfter(ControlTimeout(options));
                CancellationToken controlToken = controlDeadline.Token;
                try
                {
                    playerDelays[0] = options.InputDelay;
                    bool handshakeOk = true;
                    foreach (NetplayControlChannel control in controls)
                    {
                        byte[]? payload = await control.ReceiveAsync(controlToken).ConfigureAwait(false);
                        bytesReceived += payload?.Length ?? 0;
                        if (payload is null
                            || !NetplayControlCodec.TryDecodeJoinRequest(payload, out NetplayJoinRequest request))
                        {
                            failure = "A joining peer sent an invalid control request.";
                            handshakeOk = false;
                            break;
                        }

                        bool slotSpectator = lobbySession is not null
                            ? LobbyProtocol.IsSpectatorSlot(control.PeerSlot)
                            : false;
                        if (request.ContentHash != contentHash
                            || request.PlayerCount != playerCount
                            || !string.Equals(request.DiscId, discId, StringComparison.Ordinal)
                            || request.Spectator != slotSpectator)
                        {
                            bytesSent += await SendResponseAsync(
                                    control,
                                    new NetplayJoinResponse(
                                        false,
                                        NetplayControlReason.ContentMismatch,
                                        sessionId,
                                        contentHash,
                                        0,
                                        0,
                                        (byte)playerCount,
                                        "BIOS, disc, tuning, player count, or role does not match."),
                                    controlToken)
                                .ConfigureAwait(false);
                            failure = "A joining peer does not match this BIOS, disc, tuning, or role.";
                            handshakeOk = false;
                            break;
                        }

                        if (leaves.Exists(leaf => leaf.Slot == control.PeerSlot))
                        {
                            failure = "A duplicate peer slot connected to the control relay.";
                            handshakeOk = false;
                            break;
                        }

                        leaves.Add(new HostLeafControl(control, control.PeerSlot, request, slotSpectator));
                    }

                    if (!handshakeOk)
                    {
                        break;
                    }

                    for (var slot = 1; slot < playerCount; slot++)
                    {
                        HostLeafControl? leaf = leaves.Find(item => !item.IsSpectator && item.Slot == slot);
                        if (leaf is null)
                        {
                            failure = $"Player slot {slot} did not join the room.";
                            handshakeOk = false;
                            break;
                        }

                        playerDelays[slot] = NetplayDelayNegotiation.Resolve(
                            options.InputDelay,
                            leaf.Request.InputDelay,
                            autoTune: options.AutoDelay || leaf.Request.AutoDelay);
                    }

                    if (!handshakeOk)
                    {
                        break;
                    }

                    if (leaves.FindAll(static leaf => leaf.IsSpectator).Count != spectatorCount)
                    {
                        failure = "The expected spectator connections did not join the room.";
                        break;
                    }

                    byte[] initialPlayerDelays = (byte[])playerDelays.Clone();
                    foreach (HostLeafControl leaf in leaves)
                    {
                        byte delay = leaf.IsSpectator ? (byte)0 : playerDelays[leaf.Slot];
                        var response = new NetplayJoinResponse(
                            true,
                            NetplayControlReason.Accepted,
                            sessionId,
                            contentHash,
                            machine.FramesExecuted,
                            delay,
                            (byte)playerCount,
                            string.Empty)
                        {
                            PlayerInputDelays = playerDelays,
                        };
                        bytesSent += await SendResponseAsync(leaf.Control, response, controlToken)
                            .ConfigureAwait(false);
                        if (!leaf.IsSpectator)
                        {
                            sessionDelay = delay;
                        }
                    }

                    var delayRequests = new List<(HostLeafControl Leaf, byte Requested)>();
                    foreach (HostLeafControl leaf in leaves)
                    {
                        if (leaf.IsSpectator || !leaf.Request.AutoDelay)
                        {
                            continue;
                        }

                        byte[]? delayPayload = await ReceiveControlAsync(
                                leaf.Control,
                                TimeSpan.FromSeconds(5),
                                controlToken)
                            .ConfigureAwait(false);
                        bytesReceived += delayPayload?.Length ?? 0;
                        if (delayPayload is null
                            || !NetplayControlCodec.TryDecodeDelayRequest(
                                delayPayload,
                                out NetplayDelayMessage delayRequest))
                        {
                            failure = "A joining peer did not complete the delay negotiation.";
                            handshakeOk = false;
                            break;
                        }

                        delayRequests.Add((leaf, delayRequest.Frames));
                    }

                    if (!handshakeOk)
                    {
                        break;
                    }

                    foreach ((HostLeafControl leaf, byte requested) in delayRequests)
                    {
                        if (playerCount == 2)
                        {
                            byte symmetric = NetplayDelayNegotiation.Resolve(
                                Math.Max(playerDelays[0], playerDelays[1]),
                                requested,
                                autoTune: true);
                            playerDelays[0] = symmetric;
                            playerDelays[1] = symmetric;
                        }
                        else
                        {
                            playerDelays[leaf.Slot] = NetplayDelayNegotiation.Resolve(
                                playerDelays[leaf.Slot],
                                requested,
                                autoTune: true);
                        }
                    }

                    foreach ((HostLeafControl leaf, _) in delayRequests)
                    {
                        byte finalDelay = playerCount == 2
                            ? playerDelays[0]
                            : playerDelays[leaf.Slot];
                        byte[] delayResponse = NetplayControlCodec.EncodeDelayResponse(
                            new NetplayDelayMessage(finalDelay));
                        await leaf.Control.SendAsync(delayResponse, controlToken).ConfigureAwait(false);
                        bytesSent += delayResponse.Length;
                    }

                    bool profileChanged = false;
                    for (var slot = 0; slot < playerDelays.Length; slot++)
                    {
                        if (playerDelays[slot] != initialPlayerDelays[slot])
                        {
                            profileChanged = true;
                            break;
                        }
                    }

                    if (profileChanged)
                    {
                        byte[] profilePayload = NetplayControlCodec.EncodeDelayProfile(playerDelays);
                        foreach (HostLeafControl leaf in leaves)
                        {
                            // In a two-player session the symmetric DelayResponse already
                            // updated the negotiating player's profile. Three/four-player
                            // sessions and spectators need the complete final profile.
                            if (playerCount == 2
                                && delayRequests.Exists(item => ReferenceEquals(item.Leaf, leaf)))
                            {
                                continue;
                            }

                            await leaf.Control.SendAsync(profilePayload, controlToken)
                                .ConfigureAwait(false);
                            bytesSent += profilePayload.Length;
                        }
                    }

                    if (!handshakeOk)
                    {
                        break;
                    }

                    // The host reports its own local input delay, matching the join side's
                    // per-player delay report for three/four-player sessions.
                    sessionDelay = playerDelays[0];

                    NetplayStateMessage state;
                    try
                    {
                        state = NetplayStateTransfer.Capture(machine, discId);
                    }
                    catch (Exception exception) when (exception is IOException
                        or InvalidOperationException
                        or ArgumentException)
                    {
                        failure = $"The hosting state could not be captured: {exception.Message}";
                        break;
                    }

                    if (initialStartFrame < 0)
                    {
                        initialStartFrame = state.StartFrame;
                    }

                    byte[] statePayload = NetplayControlCodec.Encode(state);
                    bool allAcked = true;
                    foreach (HostLeafControl leaf in leaves)
                    {
                        await leaf.Control.SendAsync(statePayload, controlToken).ConfigureAwait(false);
                        bytesSent += statePayload.Length;
                        byte[]? ackPayload = await leaf.Control.ReceiveAsync(controlToken).ConfigureAwait(false);
                        bytesReceived += ackPayload?.Length ?? 0;
                        if (ackPayload is null
                            || !NetplayControlCodec.TryDecodeStateAck(ackPayload, out NetplayStateAck ack)
                            || !ack.Ok
                            || ack.StartFrame != state.StartFrame
                            || ack.FrameHash != state.FrameHash)
                        {
                            failure = ackPayload is null
                                ? "A joining peer closed the control channel during state sync."
                                : "A joining peer rejected or mis-validated the transferred state.";
                            allAcked = false;
                            break;
                        }
                    }

                    if (!allAcked)
                    {
                        break;
                    }

                    lastFrame = state.StartFrame;
                    lastHash = state.FrameHash;
                    failure = null;
                    Console.Error.WriteLine(
                        $"5DO netplay host: {playerCount} player(s) and {spectatorCount} spectator(s) "
                        + $"connected; state at frame {state.StartFrame}, delay {sessionDelay}, "
                        + $"running {options.Frames - totalFrames} frame(s).");
                }
                catch (OperationCanceledException)
                {
                    failure = "Timed out during the netplay control handshake.";
                }
                catch (Exception exception) when (exception is IOException
                    or InvalidDataException
                    or SocketException
                    or ArgumentException)
                {
                    failure = $"Netplay control handshake failed: {exception.Message}";
                }
                finally
                {
                    foreach (NetplayControlChannel control in controls)
                    {
                        control.Dispose();
                    }
                }

                if (failure is not null)
                {
                    break;
                }

                INetplayTransport rawTransport = lobbyRoom is null
                    ? new UdpNetplayTransport(port, remote: null, bindAddress: IPAddress.Any)
                    : CreateLobbyTransport(
                        lobbyRoom.Room,
                        lobbyRoom.HostToken,
                        0,
                        options);
                LobbyNetplayTransport? lobbyTransport = rawTransport as LobbyNetplayTransport;
                using INetplayTransport packetTransport = rawTransport;
                using INetplayTransport secureTransport = NetplayTransportSecurity.Wrap(
                    rawTransport,
                    CreateSecurityContext(
                        options,
                        localSlot: 0,
                        defaultRemoteSlot: 1,
                        playerCount,
                        isSpectator: false,
                        lobbySession?.SecretKey ?? options.NetKey,
                        sessionId,
                        contentHash));
                using var session = new LockstepSession(
                    secureTransport,
                    new NetplayOptions
                    {
                        Role = NetplayRole.Host,
                        InputDelayFrames = playerDelays[0],
                        PlayerCount = (byte)playerCount,
                        LocalSlot = 0,
                        PlayerInputDelays = playerDelays,
                        IsSpectator = false,
                        SessionId = sessionId,
                        ContentHash = contentHash,
                        FirstFrame = lastFrame,
                        CompareAudioHashes = !options.NoAudioHash,
                        StepTimeout = TimeSpan.FromSeconds(5),
                    },
                    localInput);
                if (!session.StartNegotiated())
                {
                    failure = session.FailureMessage ?? "The hosting session did not start.";
                    break;
                }

                chat.Attach(session);
                using var peer = new NetplayMachinePeer(machine, session);
                long remaining = options.Frames - totalFrames;
                var run = RunPeer(peer, remaining);
                totalFrames += run.Frames;
                lastFrame = run.LastFrame >= 0 ? run.LastFrame : machine.FramesExecuted;
                if (run.LastFrame >= 0)
                {
                    lastHash = run.LastFrameHash;
                    lastAudioHash = run.LastAudioHash;
                }

                bytesSent += session.Metrics.BytesSent;
                bytesReceived += session.Metrics.BytesReceived;
                if (lobbyTransport is not null)
                {
                    transport = FormatTransport(lobbyTransport.TransportMode);
                }

                if (run.Completed)
                {
                    break;
                }

                failure = run.Failure;
                if (run.SessionState == NetplaySessionState.Desynchronized
                    || options.ReconnectTimeoutSeconds == 0)
                {
                    break;
                }

                reconnects++;
                Console.Error.WriteLine(
                    $"5DO netplay host: connection lost at frame {lastFrame}; waiting for reconnect.");
            }

            return new NetplayRunResult(
                failure is null && totalFrames == options.Frames,
                port,
                totalFrames,
                initialStartFrame >= 0 ? initialStartFrame : lastFrame,
                sessionId,
                lastHash,
                lastAudioHash,
                reconnects,
                bytesSent,
                bytesReceived,
                failure,
                options.LobbyUrl ?? string.Empty,
                lobbyRoom?.Room.JoinCode ?? string.Empty,
                transport,
                sessionDelay);
        }
        finally
        {
            if (lobbyClient is not null && lobbyRoom is not null)
            {
                await CloseLobbyRoomAsync(lobbyClient, lobbyRoom).ConfigureAwait(false);
            }
        }
    }

    private static async Task<NetplayControlChannel[]> ConnectHostControlsAsync(
        NetplayControlListener listener,
        CreateRoomResponse? lobbyRoom,
        LobbyNetplaySession? lobbySession,
        int expectedLeaves,
        NetplayCliOptions options,
        CancellationToken cancellationToken)
    {
        if (lobbyRoom is null || lobbySession is null)
        {
            NetplayChannelOptions channelOptions = CreateChannelOptions(options, options.NetKey);
            NetplayControlChannel accepted = await listener
                .AcceptAsync(cancellationToken, channelOptions)
                .ConfigureAwait(false);
            return [accepted];
        }

        var tasks = new Task<NetplayControlChannel>[expectedLeaves];
        NetplayChannelOptions lobbyOptions = CreateChannelOptions(options, lobbySession.SecretKey);
        for (var i = 0; i < expectedLeaves; i++)
        {
            tasks[i] = LobbyControlRelay.ConnectAsync(
                lobbyRoom.Room.ControlRelay.Host,
                lobbyRoom.Room.ControlRelay.Port,
                lobbySession.RoomId,
                lobbySession.Token,
                0,
                cancellationToken,
                lobbyOptions);
        }

        try
        {
            return await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch
        {
            foreach (Task<NetplayControlChannel> task in tasks)
            {
                if (task.IsCompletedSuccessfully)
                {
                    task.Result.Dispose();
                }
            }

            throw;
        }
    }

    private static async Task<NetplayRunResult> RunJoinAsync(
        NetplayCliOptions options,
        byte[] bios1,
        byte[] bios2,
        EmulatorTuning tuning,
        string discId,
        ulong contentHash,
        Func<long, ControllerState> localInput)
    {
        string host = options.Host!;
        using LobbyApiClient? lobbyClient = CreateLobbyClient(options);
        JoinRoomResponse? lobbyRoom = null;
        string? setupFailure = null;
        if (lobbyClient is not null)
        {
            try
            {
                lobbyRoom = await lobbyClient
                    .JoinRoomAsync(
                        host,
                        new JoinRoomRequest
                        {
                            Emulator = LobbyProtocol.Emulator5Do,
                            ProtocolVersion = LobbyProtocol.Version,
                            ContentId = discId,
                            ContentHash = FormatContentHash(contentHash),
                            DisplayName = options.LobbyName,
                            Spectator = options.JoinSpectator,
                        },
                        CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is LobbyApiException
                or HttpRequestException
                or TaskCanceledException
                or ArgumentException)
            {
                setupFailure = $"Lobby join failed: {exception.Message}";
            }
        }

        if (setupFailure is not null)
        {
            return FailedResult(options, setupFailure);
        }

        if (options.JoinSpectator && lobbyRoom is null)
        {
            return FailedResult(options, "Spectator mode requires --lobby.");
        }

        LobbyNetplaySession? lobbySession = null;
        if (lobbyRoom is not null)
        {
            if (lobbyRoom.Room.ControlRelay.Port == 0)
            {
                return FailedResult(
                    options,
                    "The lobby did not allocate a TCP control relay.",
                    roomCode: lobbyRoom.Room.JoinCode);
            }

            try
            {
                lobbySession = LobbyNetplaySession.ForJoin(
                    lobbyClient!.BaseUri,
                    lobbyRoom,
                    options.LobbyMode,
                    TimeSpan.FromSeconds(options.LobbyDirectTimeoutSeconds),
                    options.AllowInsecureLobby);
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException)
            {
                return FailedResult(
                    options,
                    $"Lobby room data is invalid: {exception.Message}",
                    roomCode: lobbyRoom.Room.JoinCode);
            }
        }

        bool spectator = lobbySession?.IsSpectator == true;
        byte localSlot = lobbySession?.Slot ?? 1;
        int playerCount = lobbySession?.PlayerCount ?? options.Players;
        if (playerCount is < 2 or > NetplayOptions.MaximumPlayerCount)
        {
            return FailedResult(options, "The session player count is outside the supported 2-4 range.");
        }

        IPAddress address = lobbyRoom is null ? ResolveAddress(host) : IPAddress.Loopback;
        using IDiscSource disc = DiscImageFactory.Open(options.DiscPath, logger: Program.Logger);
        FiveDoMachine machine = CreateMachine(bios1, bios2, disc, tuning);
        var totalFrames = 0L;
        var reconnects = 0;
        var bytesSent = 0L;
        var bytesReceived = 0L;
        var lastFrame = 0L;
        var initialStartFrame = -1L;
        var lastHash = 0u;
        var lastAudioHash = 0u;
        var transport = "direct";
        var sessionDelay = options.InputDelay;
        var lastHandshakeRttMs = 0.0;
        ulong sessionId = 0;
        string? failure = null;
        using var chat = new CliChatRelay();
        string joinDescription = lobbySession is null
            ? $"connecting to {host}:{options.Port}."
            : spectator
                ? $"joining room {lobbyRoom!.Room.JoinCode} as read-only spectator."
                : $"joining room {lobbyRoom!.Room.JoinCode} as player {localSlot + 1}.";
        Console.Error.WriteLine($"5DO netplay join: {joinDescription}");

        long completedBeforeRun;
        while (totalFrames < options.Frames)
        {
            NetplayControlChannel control;
            try
            {
                using var connect = new CancellationTokenSource(ControlTimeout(options));
                control = lobbyRoom is null
                    ? await NetplayControlChannel
                        .ConnectAsync(
                            address.ToString(),
                            options.Port,
                            connect.Token,
                            CreateChannelOptions(options, options.NetKey))
                        .ConfigureAwait(false)
                    : await LobbyControlRelay
                        .ConnectAsync(
                            lobbyRoom.Room.ControlRelay.Host,
                            lobbyRoom.Room.ControlRelay.Port,
                            lobbySession!.RoomId,
                            lobbySession.Token,
                            lobbySession.Slot,
                            connect.Token,
                            CreateChannelOptions(options, lobbySession.SecretKey))
                        .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                failure = "Timed out connecting to the hosting peer.";
                break;
            }
            catch (Exception exception) when (exception is SocketException
                or IOException
                or InvalidDataException
                or ArgumentException)
            {
                failure = $"Could not connect to the hosting peer: {exception.Message}";
                break;
            }

            byte[] playerDelays;
            using (control)
            {
                using var controlDeadline = new CancellationTokenSource(ControlTimeout(options));
                CancellationToken controlToken = controlDeadline.Token;
                try
                {
                    if (control.PeerSlot != 0)
                    {
                        failure = "The control relay paired with an unexpected peer slot.";
                        break;
                    }

                    byte requestedDelay = options.InputDelay;
                    if (!spectator && options.AutoDelay && reconnects > 0 && lastHandshakeRttMs > 0)
                    {
                        requestedDelay = NetplayDelayNegotiation.Recommend(
                            requestedDelay,
                            lastHandshakeRttMs,
                            autoTune: true);
                    }

                    bool negotiateDelay = !spectator && options.AutoDelay;
                    var request = new NetplayJoinRequest(
                        reconnects == 0 ? NetplayJoinKind.Fresh : NetplayJoinKind.Reconnect,
                        contentHash,
                        sessionId,
                        lastFrame,
                        lastHash,
                        requestedDelay,
                        (byte)playerCount,
                        discId)
                    {
                        AutoDelay = negotiateDelay,
                        Spectator = spectator,
                    };
                    long requestStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    byte[] requestPayload = NetplayControlCodec.Encode(request);
                    await control.SendAsync(requestPayload, controlToken).ConfigureAwait(false);
                    bytesSent += requestPayload.Length;

                    byte[]? responsePayload = await control.ReceiveAsync(controlToken)
                        .ConfigureAwait(false);
                    lastHandshakeRttMs = System.Diagnostics.Stopwatch
                        .GetElapsedTime(requestStarted)
                        .TotalMilliseconds;
                    bytesReceived += responsePayload?.Length ?? 0;
                    if (responsePayload is null
                        || !NetplayControlCodec.TryDecodeJoinResponse(responsePayload, out NetplayJoinResponse response)
                        || !response.Accepted)
                    {
                        failure = responsePayload is null
                            ? "The hosting peer closed the control channel."
                            : "The hosting peer rejected the join request.";
                        break;
                    }

                    if (response.ContentHash != contentHash
                        || response.PlayerCount != playerCount)
                    {
                        failure = "The hosting peer's BIOS, disc, tuning, or player count does not match.";
                        break;
                    }

                    sessionId = response.SessionId;
                    sessionDelay = response.InputDelay;
                    playerDelays = response.PlayerInputDelays;
                    if (playerDelays.Length == 0)
                    {
                        playerDelays = new byte[playerCount];
                        Array.Fill(playerDelays, sessionDelay);
                    }

                    if (playerDelays.Length != playerCount)
                    {
                        failure = "The hosting peer sent an invalid per-player delay profile.";
                        break;
                    }

                    if (!spectator)
                    {
                        sessionDelay = playerDelays[localSlot];
                    }

                    NetplayStateMessage? state = null;
                    if (negotiateDelay)
                    {
                        byte negotiated = NetplayDelayNegotiation.Recommend(
                            sessionDelay,
                            lastHandshakeRttMs,
                            autoTune: true);
                        byte[] delayPayload = NetplayControlCodec.EncodeDelayRequest(
                            new NetplayDelayMessage(negotiated));
                        await control.SendAsync(delayPayload, controlToken).ConfigureAwait(false);
                        bytesSent += delayPayload.Length;
                    }

                    bool awaitingDelayDecision = negotiateDelay;
                    while (true)
                    {
                        byte[]? decision = awaitingDelayDecision
                            ? await ReceiveControlAsync(
                                    control,
                                    TimeSpan.FromSeconds(5),
                                    controlToken)
                                .ConfigureAwait(false)
                            : await control.ReceiveAsync(controlToken).ConfigureAwait(false);
                        awaitingDelayDecision = false;
                        bytesReceived += decision?.Length ?? 0;
                        if (decision is null)
                        {
                            failure = negotiateDelay
                                ? "The hosting peer closed the control channel during delay negotiation."
                                : "The hosting peer did not send a readable state.";
                            break;
                        }

                        if (NetplayControlCodec.TryDecodeDelayResponse(
                            decision,
                            out NetplayDelayMessage accepted))
                        {
                            sessionDelay = accepted.Frames;
                            if (playerCount == 2)
                            {
                                playerDelays[0] = sessionDelay;
                                playerDelays[1] = sessionDelay;
                            }
                            else if (!spectator)
                            {
                                playerDelays[localSlot] = sessionDelay;
                            }

                            continue;
                        }

                        if (NetplayControlCodec.TryDecodeDelayProfile(
                            decision,
                            out byte[] profile))
                        {
                            if (profile.Length != playerCount)
                            {
                                failure = "The hosting peer sent an invalid per-player delay profile.";
                                break;
                            }

                            playerDelays = profile;
                            if (!spectator)
                            {
                                sessionDelay = playerDelays[localSlot];
                            }

                            continue;
                        }

                        if (NetplayControlCodec.TryDecodeState(decision, out NetplayStateMessage? decoded)
                            && decoded is not null)
                        {
                            // A host that predates delay negotiation sends the state immediately.
                            state = decoded;
                            break;
                        }

                        failure = negotiateDelay
                            ? "The hosting peer sent an invalid delay response."
                            : "The hosting peer did not send a readable state.";
                        break;
                    }

                    if (state is null)
                    {
                        break;
                    }

                    if (!NetplayStateTransfer.TryApply(machine, state, discId, out string? stateError))
                    {
                        var nack = new NetplayStateAck(state.StartFrame, state.FrameHash, false, stateError ?? "invalid");
                        byte[] nackPayload = NetplayControlCodec.Encode(nack);
                        await control.SendAsync(nackPayload, controlToken).ConfigureAwait(false);
                        bytesSent += nackPayload.Length;
                        failure = stateError;
                        break;
                    }

                    var ack = new NetplayStateAck(state.StartFrame, state.FrameHash, true, string.Empty);
                    byte[] ackPayloadOut = NetplayControlCodec.Encode(ack);
                    await control.SendAsync(ackPayloadOut, controlToken).ConfigureAwait(false);
                    bytesSent += ackPayloadOut.Length;
                    if (initialStartFrame < 0)
                    {
                        initialStartFrame = state.StartFrame;
                    }

                    lastFrame = state.StartFrame;
                    lastHash = state.FrameHash;
                    failure = null;
                    completedBeforeRun = CompletedFramesForState(initialStartFrame, state.StartFrame, options.Frames);
                    totalFrames = completedBeforeRun;
                    Console.Error.WriteLine(
                        $"5DO netplay join: state loaded at frame {state.StartFrame}; "
                        + $"delay {sessionDelay}, running {options.Frames - completedBeforeRun} frame(s).");
                    if (totalFrames >= options.Frames)
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    failure = "Timed out during the netplay control handshake.";
                    break;
                }
                catch (Exception exception) when (exception is IOException
                    or InvalidDataException
                    or SocketException
                    or ArgumentException)
                {
                    failure = $"Netplay control handshake failed: {exception.Message}";
                    break;
                }
            }

            if (failure is not null)
            {
                break;
            }

            INetplayTransport rawTransport = lobbyRoom is null
                ? new UdpNetplayTransport(
                    0,
                    new IPEndPoint(address, options.Port),
                    IPAddress.Any)
                : CreateLobbyTransport(
                    lobbyRoom.Room,
                    lobbyRoom.SlotToken,
                    localSlot,
                    options);
            LobbyNetplayTransport? lobbyTransport = rawTransport as LobbyNetplayTransport;
            using INetplayTransport packetTransport = rawTransport;
            using INetplayTransport secureTransport = NetplayTransportSecurity.Wrap(
                rawTransport,
                CreateSecurityContext(
                    options,
                    localSlot,
                    defaultRemoteSlot: 0,
                    playerCount,
                    spectator,
                    lobbySession?.SecretKey ?? options.NetKey,
                    sessionId,
                    contentHash));
            using var session = new LockstepSession(
                secureTransport,
                new NetplayOptions
                {
                    Role = NetplayRole.Join,
                    InputDelayFrames = sessionDelay,
                    PlayerCount = (byte)playerCount,
                    LocalSlot = localSlot,
                    PlayerInputDelays = playerDelays,
                    IsSpectator = spectator,
                    SessionId = sessionId,
                    ContentHash = contentHash,
                    FirstFrame = lastFrame,
                    CompareAudioHashes = !options.NoAudioHash,
                    StepTimeout = TimeSpan.FromSeconds(5),
                },
                localInput);
            if (!session.StartNegotiated())
            {
                failure = session.FailureMessage ?? "The joining session did not start.";
                break;
            }

            chat.Attach(session);
            using var peer = new NetplayMachinePeer(machine, session);
            long remaining = options.Frames - completedBeforeRun;
            var simulatedExit = !spectator
                && options.ExitAfterFrames > 0
                && reconnects == 0
                && remaining > options.ExitAfterFrames;
            if (simulatedExit)
            {
                remaining = options.ExitAfterFrames;
            }

            var run = RunPeer(peer, remaining, complete: !simulatedExit);
            totalFrames = Math.Min(options.Frames, completedBeforeRun + run.Frames);
            lastFrame = run.LastFrame >= 0 ? run.LastFrame : machine.FramesExecuted;
            if (run.LastFrame >= 0)
            {
                lastHash = run.LastFrameHash;
                lastAudioHash = run.LastAudioHash;
            }

            bytesSent += session.Metrics.BytesSent;
            bytesReceived += session.Metrics.BytesReceived;
            if (lobbyTransport is not null)
            {
                transport = FormatTransport(lobbyTransport.TransportMode);
            }

            if (simulatedExit)
            {
                failure = "Simulated join exit for reconnect testing.";
                break;
            }

            if (run.Completed)
            {
                break;
            }

            failure = run.Failure;
            if (run.SessionState == NetplaySessionState.Desynchronized
                || options.ReconnectTimeoutSeconds == 0)
            {
                break;
            }

            reconnects++;
        }

        return new NetplayRunResult(
            failure is null && totalFrames == options.Frames,
            lobbyRoom?.Room.ControlRelay.Port ?? options.Port,
            totalFrames,
            initialStartFrame >= 0 ? initialStartFrame : lastFrame,
            sessionId,
            lastHash,
            lastAudioHash,
            reconnects,
            bytesSent,
            bytesReceived,
            failure,
            options.LobbyUrl ?? string.Empty,
            lobbyRoom?.Room.JoinCode ?? string.Empty,
            transport,
            sessionDelay);
    }

    private static NetplayRunResult FailedResult(
        NetplayCliOptions options,
        string failure,
        string roomCode = "")
    {
        return new NetplayRunResult(
            false,
            options.Port,
            0,
            -1,
            0,
            0,
            0,
            0,
            0,
            0,
            failure,
            options.LobbyUrl ?? string.Empty,
            roomCode,
            "none");
    }

    private static NetplayChannelOptions CreateChannelOptions(NetplayCliOptions options, byte[]? secret)
    {
        return new NetplayChannelOptions
        {
            Mode = options.PlaintextLan
                ? NetplaySecurityMode.LanDebugPlaintext
                : NetplaySecurityMode.Encrypted,
            PreSharedKey = secret,
        };
    }

    private static NetplaySecurityContext CreateSecurityContext(
        NetplayCliOptions options,
        byte localSlot,
        byte defaultRemoteSlot,
        int playerCount,
        bool isSpectator,
        byte[]? secret,
        ulong sessionId,
        ulong contentHash)
    {
        return new NetplaySecurityContext
        {
            Mode = options.PlaintextLan
                ? NetplaySecurityMode.LanDebugPlaintext
                : NetplaySecurityMode.Encrypted,
            LocalSlot = localSlot,
            DefaultRemoteSlot = defaultRemoteSlot,
            PlayerCount = playerCount,
            IsSpectator = isSpectator,
            PreSharedKey = secret,
            SessionId = sessionId,
            ContentHash = contentHash,
        };
    }

    private sealed record HostLeafControl(
        NetplayControlChannel Control,
        byte Slot,
        NetplayJoinRequest Request,
        bool IsSpectator);
    private static LobbyApiClient? CreateLobbyClient(NetplayCliOptions options)
    {
        return options.LobbyUrl is null
            ? null
            : new LobbyApiClient(
                new Uri(options.LobbyUrl),
                httpClient: null,
                allowInsecureLan: options.AllowInsecureLobby);
    }

    private static LobbyNetplayTransport CreateLobbyTransport(
        RoomConnectionInfo room,
        string token,
        byte slot,
        NetplayCliOptions options)
    {
        return new LobbyNetplayTransport(
            new LobbyTransportOptions
            {
                Host = room.UdpRendezvous.Host,
                RendezvousPort = room.UdpRendezvous.Port,
                RelayPort = room.UdpRelay.Port,
                RoomId = ParseRoomId(room.UdpRoomId),
                Token = ParseToken(token),
                Slot = slot,
                MaxPlayers = room.MaxPlayers,
                MaxSpectators = room.MaxSpectators,
                LocalPort = 0,
                Mode = options.LobbyMode,
                DirectTimeout = TimeSpan.FromSeconds(options.LobbyDirectTimeoutSeconds),
            });
    }

    private static async Task CloseLobbyRoomAsync(LobbyApiClient client, CreateRoomResponse room)
    {
        try
        {
            await client
                .CloseRoomAsync(room.Room.JoinCode, room.HostToken, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is LobbyApiException
            or HttpRequestException
            or TaskCanceledException
            or SocketException
            or IOException)
        {
            // Best effort: the room also expires on its own.
        }
    }

    private static string FormatContentHash(ulong hash)
    {
        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static ulong ParseRoomId(string value)
    {
        return ulong.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static Guid ParseToken(string value)
    {
        return Guid.ParseExact(value, "N");
    }

    private static string FormatTransport(LobbyTransportMode mode)
    {
        return mode switch
        {
            LobbyTransportMode.Direct => "direct",
            LobbyTransportMode.Relay => "relay",
            _ => "auto",
        };
    }

    private static async Task<int> SendResponseAsync(
        NetplayControlChannel control,
        NetplayJoinResponse response,
        CancellationToken cancellationToken)
    {
        byte[] payload = NetplayControlCodec.Encode(response);
        await control.SendAsync(payload, cancellationToken).ConfigureAwait(false);
        return payload.Length;
    }

    private static async Task<byte[]?> ReceiveControlAsync(
        NetplayControlChannel control,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(timeout);
        try
        {
            return await control.ReceiveAsync(limited.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            return null;
        }
    }

    private static FiveDoMachine CreateMachine(
        byte[] bios1,
        byte[] bios2,
        IDiscSource disc,
        EmulatorTuning tuning)
    {
        var machine = GameSessionBootstrapper.CreateMachine(tuning);
        machine.LoadBios(bios1, bios2);
        machine.InsertDisc(disc);
        machine.Reset();
        machine.LoadNvram(NvramImage.CreateFresh().Data.Span);
        return machine;
    }

    private static Func<long, ControllerState> LoadInputScript(string? path)
    {
        if (path is null)
        {
            return _ => ControllerState.Empty;
        }

        IReadOnlyList<InputScriptEntry> entries = InputScript.Load(path);
        return frame => FindEntry(entries, frame);
    }

    private static ControllerState FindEntry(IReadOnlyList<InputScriptEntry> entries, long frame)
    {
        var low = 0;
        var high = entries.Count - 1;
        var match = -1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (entries[middle].Frame <= frame)
            {
                match = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        while (match >= 0 && entries[match].Player != 0)
        {
            match--;
        }

        return match >= 0 ? entries[match].State : ControllerState.Empty;
    }

    private static IPAddress ResolveAddress(string host)
    {
        if (IPAddress.TryParse(host, out IPAddress? address))
        {
            if (address.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ArgumentException("The host address has no IPv4 endpoint.", nameof(host));
            }

            return address;
        }

        IPAddress[] addresses = Dns.GetHostAddresses(host);
        return addresses.FirstOrDefault(static candidate => candidate.AddressFamily == AddressFamily.InterNetwork)
            ?? throw new ArgumentException("The host address has no IPv4 endpoint.", nameof(host));
    }

    /// <summary>
    /// Computes how many frames count toward the requested session total after the join
    /// rebases onto a host state snapshot. The join can run ahead of the host by the input
    /// delay before reconnecting, so pre-reconnect counters overstate its progress; the
    /// rebased host frame is authoritative.
    /// </summary>
    internal static long CompletedFramesForState(long initialStartFrame, long stateStartFrame, long targetFrames)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(targetFrames);
        return Math.Clamp(stateStartFrame - initialStartFrame, 0, targetFrames);
    }

    private static ulong CreateSessionId()
    {
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes);
    }

    internal static byte[] ParseNetKey(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 64)
        {
            throw new ArgumentException(
                "--netkey must be 64 hexadecimal digits (32 bytes).",
                nameof(value));
        }

        try
        {
            return Convert.FromHexString(value);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException(
                "--netkey is not valid hexadecimal.",
                nameof(value),
                exception);
        }
    }

    private static TimeSpan ControlTimeout(NetplayCliOptions options)
    {
        int seconds = options.ReconnectTimeoutSeconds > 0 ? options.ReconnectTimeoutSeconds : 30;
        return TimeSpan.FromSeconds(seconds);
    }

    private static PeerRun RunPeer(NetplayMachinePeer peer, long frames, bool complete = true)
    {
        var count = 0L;
        for (var i = 0L; i < frames; i++)
        {
            NetplayFrameResult result = peer.RunFrame();
            while (peer.Session.TryDequeueChat(out string? text))
            {
                Console.Error.WriteLine($"[chat] peer: {text}");
            }

            if (!result.Advanced)
            {
                break;
            }

            count++;
        }

        if (complete && peer.Session.State == NetplaySessionState.Running)
        {
            peer.Session.Complete();
        }

        return new PeerRun(
            count,
            peer.LastPublishedFrame,
            peer.LastPublishedFrameHash,
            peer.Audio.Hash,
            peer.Session.State == NetplaySessionState.Completed,
            peer.Session.State,
            peer.Session.FailureMessage);
    }

    /// <summary>
    /// Reads chat lines from the console and forwards them to whichever session is active.
    /// Interactive input is skipped when stdin is redirected (CI, pipes, or JSON scripting).
    /// </summary>
    private sealed class CliChatRelay : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private LockstepSession? _session;

        public CliChatRelay()
        {
            if (Console.IsInputRedirected)
            {
                return;
            }

            var thread = new Thread(ReadLoop)
            {
                IsBackground = true,
                Name = "netplay chat",
            };
            thread.Start();
        }

        public void Attach(LockstepSession session)
        {
            Volatile.Write(ref _session, session);
        }

        public void Dispose()
        {
            _stop.Cancel();
            _stop.Dispose();
        }

        private void ReadLoop()
        {
            while (!_stop.IsCancellationRequested)
            {
                string? line;
                try
                {
                    line = Console.ReadLine();
                }
                catch (IOException)
                {
                    return;
                }

                if (line is null)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                LockstepSession? session = Volatile.Read(ref _session);
                if (session is null)
                {
                    continue;
                }

                try
                {
                    if (session.SendChat(line))
                    {
                        Console.Error.WriteLine($"[chat] you: {NetplayChatText.Normalize(line)}");
                    }
                }
                catch (ObjectDisposedException)
                {
                    // A reconnect replaced the session between the read and the send.
                }
            }
        }
    }

    private readonly record struct PeerRun(
        long Frames,
        long LastFrame,
        uint LastFrameHash,
        uint LastAudioHash,
        bool Completed,
        NetplaySessionState SessionState,
        string? Failure);

    private readonly record struct NetplayRunResult(
        bool Ok,
        int Port,
        long Frames,
        long StartFrame,
        ulong SessionId,
        uint FinalFrameHash,
        uint FinalAudioHash,
        int Reconnects,
        long BytesSent,
        long BytesReceived,
        string? Failure,
        string Lobby = "",
        string RoomCode = "",
        string Transport = "",
        int InputDelay = 0);

    private sealed class NetplayCliOptions
    {
        public required string Mode { get; init; }

        public string? Host { get; init; }

        public required string DiscPath { get; init; }

        public required string BiosPath { get; init; }

        public string? Bios2Path { get; init; }

        public string? InputScriptPath { get; init; }

        public int Port { get; init; } = 5600;

        public byte InputDelay { get; init; } = 4;

        public int Frames { get; init; } = 3600;

        public int ReconnectTimeoutSeconds { get; init; } = 30;

        public int ExitAfterFrames { get; init; }

        public bool AutoDelay { get; init; } = true;

        public string Profile { get; init; } = "compatible";

        public bool Json { get; init; }

        public bool HighResolution { get; init; }

        public bool TrueHighResolution { get; init; }

        public bool NoAudioHash { get; init; }

        public string? LobbyUrl { get; init; }

        public string? LobbyName { get; init; }

        public int Players { get; init; } = 2;

        public int Spectators { get; init; }

        public bool JoinSpectator { get; init; }

        public bool AllowInsecureLobby { get; init; }

        public bool PlaintextLan { get; init; }

        public byte[]? NetKey { get; init; }

        public LobbyTransportMode LobbyMode { get; init; } = LobbyTransportMode.Auto;

        public int LobbyDirectTimeoutSeconds { get; init; } = 3;

        public static NetplayCliOptions Parse(string[] args)
        {
            if (args.Length < 2
                || (!string.Equals(args[1], "host", StringComparison.Ordinal)
                    && !string.Equals(args[1], "join", StringComparison.Ordinal)))
            {
                throw new ArgumentException(
                    "Use 'netplay host <disc>' or 'netplay join <host> <disc>'.",
                    nameof(args));
            }

            var mode = args[1];
            var positionals = new List<string>();
            string? bios = null;
            string? bios2 = null;
            string? inputScript = null;
            var port = 5600;
            var delay = 4;
            var frames = 3600;
            var reconnect = 30;
            var exitAfter = 0;
            var autoDelay = true;
            var profile = "compatible";
            var json = false;
            var highResolution = false;
            var trueHighResolution = false;
            var noAudioHash = false;
            string? lobbyUrl = null;
            string? lobbyName = null;
            var lobbyMode = LobbyTransportMode.Auto;
            var lobbyTimeout = 3;
            var players = 2;
            var spectators = 0;
            var joinSpectator = false;
            var allowInsecureLobby = false;
            var plaintextLan = false;
            byte[]? netKey = null;

            for (var i = 2; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--bios":
                        bios = Next(args, ref i);
                        break;
                    case "--bios2":
                        bios2 = Next(args, ref i);
                        break;
                    case "--input-script":
                        inputScript = Next(args, ref i);
                        break;
                    case "--port":
                        port = ParseInt(Next(args, ref i), "--port");
                        break;
                    case "--delay":
                        delay = ParseInt(Next(args, ref i), "--delay");
                        break;
                    case "--frames":
                        frames = ParseInt(Next(args, ref i), "--frames");
                        break;
                    case "--reconnect-timeout":
                        reconnect = ParseInt(Next(args, ref i), "--reconnect-timeout");
                        break;
                    case "--exit-after":
                        exitAfter = ParseInt(Next(args, ref i), "--exit-after");
                        break;
                    case "--no-auto-delay":
                        autoDelay = false;
                        break;
                    case "--auto-delay":
                        autoDelay = true;
                        break;
                    case "--profile":
                        profile = Next(args, ref i);
                        break;
                    case "--json":
                        json = true;
                        break;
                    case "--high-res":
                        highResolution = true;
                        break;
                    case "--true-2x":
                        trueHighResolution = true;
                        highResolution = true;
                        break;
                    case "--no-audio-hash":
                        noAudioHash = true;
                        break;
                    case "--lobby":
                        lobbyUrl = Next(args, ref i);
                        break;
                    case "--lobby-name":
                        lobbyName = Next(args, ref i);
                        break;
                    case "--lobby-relay":
                        lobbyMode = LobbyTransportMode.Relay;
                        break;
                    case "--lobby-direct":
                        lobbyMode = LobbyTransportMode.Direct;
                        break;
                    case "--lobby-timeout":
                        lobbyTimeout = ParseInt(Next(args, ref i), "--lobby-timeout");
                        break;
                    case "--players":
                        players = ParseInt(Next(args, ref i), "--players");
                        break;
                    case "--spectators":
                        spectators = ParseInt(Next(args, ref i), "--spectators");
                        break;
                    case "--spectator":
                        joinSpectator = true;
                        break;
                    case "--allow-insecure-lobby":
                        allowInsecureLobby = true;
                        break;
                    case "--plaintext-lan":
                        plaintextLan = true;
                        break;
                    case "--netkey":
                        netKey = ParseNetKey(Next(args, ref i));
                        break;
                    default:
                        if (args[i].StartsWith("--", StringComparison.Ordinal))
                        {
                            throw new ArgumentException($"Unknown netplay option '{args[i]}'.", nameof(args));
                        }

                        positionals.Add(args[i]);
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(bios))
            {
                throw new ArgumentException("Netplay requires --bios <path>.", nameof(args));
            }

            if (positionals.Count == 0)
            {
                throw new ArgumentException(
                    string.Equals(mode, "host", StringComparison.Ordinal)
                        ? "Netplay host requires a disc path."
                        : "Netplay join requires a host and a disc path.",
                    nameof(args));
            }

            string? host = null;
            string disc;
            if (string.Equals(mode, "host", StringComparison.Ordinal))
            {
                if (positionals.Count != 1)
                {
                    throw new ArgumentException("Netplay host takes exactly one disc path.", nameof(args));
                }

                disc = positionals[0];
            }
            else
            {
                if (positionals.Count != 2)
                {
                    throw new ArgumentException("Netplay join takes a host and a disc path.", nameof(args));
                }

                host = positionals[0];
                disc = positionals[1];
            }

            if (port is < 1 or > 65535)
            {
                throw new ArgumentException("--port must be between 1 and 65535.", nameof(args));
            }

            if (delay is < 0 or > 120)
            {
                throw new ArgumentException("--delay must be between 0 and 120.", nameof(args));
            }

            if (frames <= 0)
            {
                throw new ArgumentException("--frames must be positive.", nameof(args));
            }

            if (reconnect < 0 || exitAfter < 0)
            {
                throw new ArgumentException(
                    "--reconnect-timeout and --exit-after must be zero or positive.",
                    nameof(args));
            }

            if (profile is not ("compatible" or "accuracy" or "performance"))
            {
                throw new ArgumentException("--profile must be compatible, accuracy, or performance.", nameof(args));
            }

            if (players is < 2 or > NetplayOptions.MaximumPlayerCount)
            {
                throw new ArgumentException("--players must be between 2 and 4.", nameof(args));
            }

            if (spectators is < 0 or > LobbyProtocol.MaximumSpectatorSlots)
            {
                throw new ArgumentException("--spectators must be between 0 and 2.", nameof(args));
            }

            if (joinSpectator && string.Equals(mode, "host", StringComparison.Ordinal))
            {
                throw new ArgumentException("--spectator is only valid for join.", nameof(args));
            }

            if ((players > 2 || spectators > 0 || joinSpectator) && lobbyUrl is null)
            {
                throw new ArgumentException(
                    "--players above 2, --spectators, and --spectator require --lobby.",
                    nameof(args));
            }

            if (plaintextLan && netKey is not null)
            {
                throw new ArgumentException(
                    "--netkey cannot be combined with --plaintext-lan.",
                    nameof(args));
            }

            if (lobbyUrl is not null)
            {
                if (netKey is not null)
                {
                    throw new ArgumentException(
                        "--netkey is for direct-IP sessions; lobby rooms use the TLS-issued room secret.",
                        nameof(args));
                }

                if (!Uri.TryCreate(lobbyUrl, UriKind.Absolute, out Uri? lobbyUri)
                    || (!string.Equals(lobbyUri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
                        && !string.Equals(lobbyUri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)))
                {
                    throw new ArgumentException("--lobby must be an absolute http or https URL.", nameof(args));
                }

                if (string.Equals(lobbyUri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
                    && !allowInsecureLobby)
                {
                    throw new ArgumentException(
                        "--lobby http:// requires --allow-insecure-lobby for explicit LAN debugging.",
                        nameof(args));
                }

                if (!string.IsNullOrWhiteSpace(lobbyName) && lobbyName.Length > 64)
                {
                    throw new ArgumentException("--lobby-name must be at most 64 characters.", nameof(args));
                }

                if (lobbyTimeout is < 1 or > 60)
                {
                    throw new ArgumentException("--lobby-timeout must be between 1 and 60 seconds.", nameof(args));
                }
            }
            else if (lobbyMode != LobbyTransportMode.Auto || lobbyTimeout != 3)
            {
                throw new ArgumentException(
                    "--lobby-relay, --lobby-direct, and --lobby-timeout require --lobby.",
                    nameof(args));
            }

            return new NetplayCliOptions
            {
                Mode = mode,
                Host = host,
                DiscPath = disc,
                BiosPath = bios,
                Bios2Path = bios2,
                InputScriptPath = inputScript,
                Port = port,
                InputDelay = (byte)delay,
                Frames = frames,
                ReconnectTimeoutSeconds = reconnect,
                ExitAfterFrames = exitAfter,
                AutoDelay = autoDelay,
                Profile = profile,
                Json = json,
                HighResolution = highResolution,
                TrueHighResolution = trueHighResolution,
                NoAudioHash = noAudioHash,
                LobbyUrl = lobbyUrl,
                LobbyName = lobbyName,
                LobbyMode = lobbyMode,
                LobbyDirectTimeoutSeconds = lobbyTimeout,
                Players = players,
                Spectators = spectators,
                JoinSpectator = joinSpectator,
                AllowInsecureLobby = allowInsecureLobby,
                PlaintextLan = plaintextLan,
                NetKey = netKey,
            };
        }

        private static string Next(string[] args, ref int index)
        {
            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"Missing value after '{args[index]}'.", nameof(args));
            }

            index++;
            return args[index];
        }

        private static int ParseInt(string value, string option)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
            {
                throw new ArgumentException($"{option} requires an integer, got '{value}'.", nameof(value));
            }

            return result;
        }
    }
}
