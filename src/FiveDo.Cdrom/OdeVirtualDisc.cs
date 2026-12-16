using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FiveDo.Cdrom;

public sealed partial class CdromDevice
{
    // Opera: FCare/Fixel ODE extensions live in the CD-ROM device because the ODE
    // replaces the CDROM-facing XBus device. The reference is opera_cdrom.c's
    // ODE_CMD_* block. Command bytes are [opcode][BE32 argument][BE16 argument],
    // so the 32-bit TOC/file id starts at index 1, not index 0.
    private const int OdeTransferSize = 2048;
    private const int OdePlaylistMax = 16;
    private const int OdeTocNameLimit = 128;
    private const uint OdeTocFlagFile = 0x00000001;
    private const uint OdeTocFlagDir = 0x00000002;
    private const uint OdeTocFlagInvalid = 0xFFFFFFFF;
    private const uint OdeTocEntryMask = 0x00FFFFFF;
    private const byte OdeBootMicroSd = 0x01;

    private static readonly string[] OdeDiscExtensions = [".iso", ".cue"];
    private static readonly char[] OdeInvalidNameChars = Path.GetInvalidFileNameChars();

    private readonly List<string> _odePlaylist = new(OdePlaylistMax);
    private readonly byte[] _odeToc = new byte[OdeTransferSize];
    private readonly byte[] _odeFileBuffer = new byte[OdeTransferSize];
    private readonly byte[] _odeWriteBuffer = new byte[OdeTransferSize];
    private string? _odeRoot;
    private string _odeCurrent = string.Empty;
    private string _odePendingLaunchPath = string.Empty;
    private FileStream? _odeFile;
    private int _odeWriteLength;
    private bool _odeWriteOverflow;
    private bool _odeRestartArmed;
    private bool _odeRestartRequested;
    private bool _odeSaveStateBlocked;

    /// <summary>
    /// Gets or sets the host directory exposed to the guest as the ODE virtual disc root.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ODE is disabled when this value is <see langword="null"/> or empty; the legacy
    /// <c>0x93</c> response and the standard CD command set are unchanged. Setting a root
    /// starts a fresh ODE session at that directory and clears the save-state block.
    /// </para>
    /// <para>
    /// The guest never receives or controls host paths. TOC entries are file names inside
    /// this directory tree, and every file command is resolved and checked against the root
    /// before the host file system is touched.
    /// </para>
    /// </remarks>
    public string? OdeRoot
    {
        get => _odeRoot;
        set
        {
            _odeRoot = string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
            ResetOdeSession();
            _odeSaveStateBlocked = false;
        }
    }

    /// <summary>Gets whether an ODE virtual root is configured.</summary>
    public bool OdeEnabled => !string.IsNullOrEmpty(_odeRoot);

    /// <summary>Gets the directory the guest's ODE TOC currently lists.</summary>
    public string OdeCurrentPath => _odeCurrent;

    /// <summary>
    /// Gets whether save states are unavailable because the guest has used the ODE API.
    /// </summary>
    /// <remarks>
    /// Opera blocks CD-ROM state serialization as soon as any ODE command executes: the
    /// guest can hold file handles and the TOC/playlist session is host state that is not
    /// part of the machine snapshot. The block is cleared by setting <see cref="OdeRoot"/>
    /// or by loading a state.
    /// </remarks>
    public bool OdeSaveStateBlocked => _odeSaveStateBlocked;

    /// <summary>Gets whether a launched playlist entry is waiting for the host to reload media.</summary>
    public bool OdeRestartPending => _odeRestartRequested;

    /// <summary>Resets the guest-visible ODE session while keeping the configured root.</summary>
    /// <remarks>
    /// Matches Opera's <c>ode_reset_session</c>: closes the guest file, returns the TOC to
    /// the root, clears the playlist and buffers, and discards a pending launch. The
    /// save-state block is not cleared; only <see cref="OdeRoot"/> assignment or a state
    /// load does that, exactly like the reference.
    /// </remarks>
    public void ResetOdeSession()
    {
        OdeCloseFile();
        _odeCurrent = _odeRoot ?? string.Empty;
        _odePlaylist.Clear();
        _odePendingLaunchPath = string.Empty;
        Array.Fill(_odeToc, (byte)0xFF);
        Array.Clear(_odeFileBuffer);
        OdeResetWriteBuffer();
        _odeRestartArmed = false;
        _odeRestartRequested = false;
    }

    /// <summary>
    /// Consumes a pending ODE playlist launch.
    /// </summary>
    /// <param name="path">The absolute disc-image path the guest selected.</param>
    /// <returns><see langword="true"/> when a launch request was pending.</returns>
    /// <remarks>
    /// The host must load the image, save/restore NVRAM as appropriate, and reset the
    /// machine before the next frame. The reference performs the same sequence from its
    /// <c>retro_run</c> loop after the <c>0xC5</c> status response has drained.
    /// </remarks>
    public bool TryConsumeOdeRestartRequest(out string path)
    {
        path = string.Empty;
        if (!_odeRestartRequested)
        {
            return false;
        }

        _odeRestartRequested = false;
        if (_odePendingLaunchPath.Length == 0)
        {
            return false;
        }

        path = _odePendingLaunchPath;
        _odePendingLaunchPath = string.Empty;
        return true;
    }

    private bool TryExecuteOdeCommand()
    {
        if (!OdeEnabled || !IsOdeOpcode(_command[0]))
        {
            return false;
        }

        // Opera sets this before dispatching, so a command that fails still blocks saves.
        _odeSaveStateBlocked = true;

        switch (_command[0])
        {
            case 0x93: // extended id
                OdeExtendedId();
                break;
            case 0xC0: // change TOC
                OdeChangeToc();
                break;
            case 0xC1: // read TOC window
                OdeReadTocWindow();
                break;
            case 0xC2: // read description
                OdeRespond(0xC2);
                break;
            case 0xC3: // clear playlist
                _odePlaylist.Clear();
                OdeRespond(0xC3);
                break;
            case 0xC4: // add playlist
                OdeAddPlaylist();
                break;
            case 0xC5: // launch playlist
                OdeLaunchPlaylist();
                break;
            case 0xD1: // read TOC list
                OdeReadTocList();
                break;
            case 0xE0: // create file
                OdeCreateFile();
                break;
            case 0xE1: // open file
                OdeOpenFile();
                break;
            case 0xE2: // seek file
                OdeSeekFile();
                break;
            case 0xE3: // read file
                OdeReadFile();
                break;
            case 0xE4: // write file
                OdeWriteFile();
                break;
            case 0xE5: // close file
                OdeCloseFile();
                OdeRespond(0xE5);
                break;
            case 0xE6: // write buffer word
                OdeWriteBufferWord();
                break;
            case 0xE7: // read file buffer
                OdeResetWriteBuffer();
                OdeDataResponse(0xE7, _odeFileBuffer);
                break;
            case 0xE8: // fast buffer send
                OdeFastBufferSend();
                break;
            case 0xF0: // start update
                OdeRespond(0xF0);
                break;
            default:
                return false;
        }

        return true;
    }

    private static bool IsOdeOpcode(byte opcode)
    {
        return opcode is 0x93 or 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC4 or 0xC5
            or 0xD1 or 0xE0 or 0xE1 or 0xE2 or 0xE3 or 0xE4 or 0xE5 or 0xE6
            or 0xE7 or 0xE8 or 0xF0;
    }

    private void OdeExtendedId()
    {
        ReadOnlySpan<byte> payload =
        [
            OdeBootMicroSd,
            (byte)'L',
            (byte)'O',
            (byte)'C',
            (byte)'O',
            (byte)'D',
            (byte)'E',
            1,
            1,
            0,
        ];
        OdeRespond(0x93, payload);
    }

    private void OdeChangeToc()
    {
        uint tocId = OdeReadBe32(1);
        if (tocId == 0)
        {
            _odeCurrent = _odeRoot!;
        }
        else if ((tocId & OdeTocEntryMask) == OdeTocEntryMask)
        {
            _odeCurrent = OdeParentPath();
        }
        else if (OdeTryFindTocPath(tocId, out string path, out bool isDirectory) && isDirectory)
        {
            _odeCurrent = path;
        }

        OdeRespond(0xC0);
    }

    private void OdeReadTocWindow()
    {
        uint tocId = OdeReadBe32(1);
        int offset = OdeReadBe16(5);
        if (offset == 0)
        {
            OdeBuildToc(tocId, 0);
        }

        Span<byte> payload = stackalloc byte[16];
        payload.Fill(0xFF);
        if (offset < OdeTransferSize)
        {
            int copyLength = Math.Min(payload.Length, OdeTransferSize - offset);
            _odeToc.AsSpan(offset, copyLength).CopyTo(payload);
        }

        OdeRespond(0xC1, payload);
    }

    private void OdeReadTocList()
    {
        uint tocId = OdeReadBe32(1);
        int count = OdeReadBe16(5);
        OdeBuildToc(tocId, count);
        OdeDataResponse(0xD1, _odeToc);
    }

    private void OdeAddPlaylist()
    {
        uint tocId = OdeReadBe32(1);
        Span<byte> payload = stackalloc byte[2];
        payload.Clear();

        if (OdeTryFindTocPath(tocId, out string path, out bool isDirectory) && !isDirectory)
        {
            payload[0] = 1;
            if (_odePlaylist.Count < OdePlaylistMax)
            {
                _odePlaylist.Add(path);
                payload[1] = 1;
            }
        }

        OdeRespond(0xC4, payload);
    }

    private void OdeLaunchPlaylist()
    {
        ClearTransfer();
        _odeRestartArmed = false;
        _odePendingLaunchPath = string.Empty;

        if (_odePlaylist.Count > 0)
        {
            // Opera reports the eject in the 0xC5 response and defers the media-access
            // latch until that response drains; otherwise CLIO latches DIPIR for this
            // unit and the status FIFO can no longer complete.
            _xbusStatus &= unchecked((byte)~(CdstTray | CdstDisc | CdstSpin | Cdst2X | CdstError));
            _odePendingLaunchPath = _odePlaylist[0];
            _odeRestartArmed = true;
        }

        OdeRespond(0xC5);
    }

    private void OdeCreateFile()
    {
        int nameLength = OdeReadBe16(1);
        OdeCloseFile();
        Span<byte> payload = stackalloc byte[1];
        payload[0] = 0;

        if (OdeTryResolveBufferName(nameLength, out string path))
        {
            _odeFile = OdeCreateStream(path);
            payload[0] = _odeFile is not null ? (byte)1 : (byte)0;
        }

        OdeResetWriteBuffer();
        OdeRespond(0xE0, payload);
    }

    private void OdeOpenFile()
    {
        bool write = _command[6] != 0;
        OdeCloseFile();
        string path = string.Empty;

        if (_command[1] == 0)
        {
            int nameLength = OdeReadBe16(2);
            if (!OdeTryResolveBufferName(nameLength, out path))
            {
                path = string.Empty;
            }
        }
        else
        {
            uint tocId = OdeReadBe32(2);
            if (OdeTryFindTocPath(tocId, out string found, out bool isDirectory) && !isDirectory)
            {
                path = found;
            }
        }

        if (path.Length != 0 && OdeIsSafeHostPath(path))
        {
            _odeFile = OdeOpenStream(path, write);
        }

        Span<byte> payload = stackalloc byte[1];
        payload[0] = _odeFile is not null ? (byte)1 : (byte)0;
        OdeResetWriteBuffer();
        OdeRespond(0xE1, payload);
    }

    private void OdeSeekFile()
    {
        uint offset = OdeReadBe32(1);
        bool success = false;
        if (_odeFile is not null)
        {
            try
            {
                _odeFile.Seek(offset, SeekOrigin.Begin);
                success = true;
            }
            catch (IOException)
            {
                success = false;
            }
            catch (NotSupportedException)
            {
                success = false;
            }
        }

        if (!success)
        {
            _xbusStatus |= CdstError;
        }

        OdeRespond(0xE2);
    }

    private void OdeReadFile()
    {
        int length = Math.Min(OdeReadBe16(1), OdeTransferSize);
        int actual = 0;
        if (_odeFile is not null)
        {
            try
            {
                actual = _odeFile.Read(_odeFileBuffer, 0, length);
            }
            catch (IOException)
            {
                _xbusStatus |= CdstError;
            }
            catch (NotSupportedException)
            {
                _xbusStatus |= CdstError;
            }
        }

        OdeResetWriteBuffer();
        Span<byte> payload = stackalloc byte[2];
        OdeWriteBe16(payload, (ushort)actual);
        OdeRespond(0xE3, payload);
    }

    private void OdeWriteFile()
    {
        int length = Math.Min(OdeReadBe16(1), OdeTransferSize);
        int actual = 0;
        if (_odeFile is not null)
        {
            try
            {
                _odeFile.Write(_odeFileBuffer, 0, length);
                actual = length;
            }
            catch (IOException)
            {
                _xbusStatus |= CdstError;
            }
            catch (NotSupportedException)
            {
                _xbusStatus |= CdstError;
            }
        }

        OdeResetWriteBuffer();
        Span<byte> payload = stackalloc byte[2];
        OdeWriteBe16(payload, (ushort)actual);
        OdeRespond(0xE4, payload);
    }

    private void OdeWriteBufferWord()
    {
        int wordOffset = OdeReadBe16(1);
        int offset = wordOffset * 4;
        if (offset + 4 <= OdeTransferSize)
        {
            _command.AsSpan(3, 4).CopyTo(_odeFileBuffer.AsSpan(offset));
        }

        OdeResetWriteBuffer();
        OdeRespond(0xE6);
    }

    private void OdeFastBufferSend()
    {
        if (_odeWriteOverflow)
        {
            _xbusStatus |= CdstError;
        }
        else if (_odeWriteLength > 0)
        {
            Array.Copy(
                _odeWriteBuffer,
                _odeFileBuffer,
                Math.Min(_odeWriteLength, OdeTransferSize));
        }

        OdeResetWriteBuffer();
        OdeRespond(0xE8);
    }

    private void OdeRespond(byte opcode)
    {
        _xbusStatus |= CdstReady;
        _poll |= PollStatus;
        SetStatus(opcode);
    }

    private void OdeRespond(byte opcode, ReadOnlySpan<byte> payload)
    {
        _xbusStatus |= CdstReady;
        StatusWithPayload(opcode, payload);
    }

    private void OdeDataResponse(byte opcode, byte[] data)
    {
        Buffer.BlockCopy(data, 0, _data, 0, OdeTransferSize);
        _dataLength = OdeTransferSize;
        _dataPointer = 0;
        _requested = 0;
        _poll |= PollData;
        OdeRespond(opcode);
    }

    private void OdeCompleteRestartIfArmed()
    {
        if (!_odeRestartArmed)
        {
            return;
        }

        _odeRestartArmed = false;
        // Opera simulates disc insertion before the host swaps media and resets.
        _xbusStatus |= CdstReady | CdstTray | CdstDisc | CdstSpin;
        _xbusStatus &= unchecked((byte)~CdstError);
        ApplyDriveSpeed();
        _poll |= PollReset;
        _odeRestartRequested = true;
    }

    private void OdeBuildToc(uint startId, int count)
    {
        Array.Fill(_odeToc, (byte)0xFF);
        if (_odeRoot is null)
        {
            return;
        }

        int position = 0;
        int emitted = 0;
        int id = 0;
        int start = (int)(startId & OdeTocEntryMask);
        int limit = count == 0 ? int.MaxValue : count;

        if (!OdeCurrentIsRoot() && start == 0 && emitted < limit)
        {
            if (OdeAddTocEntry(ref position, OdeTocFlagDir, OdeTocFlagInvalid, ".."))
            {
                emitted++;
            }
        }

        foreach (OdeDirectoryEntry entry in OdeEnumerateCurrent())
        {
            id++;
            if (start != 0 && id < start)
            {
                continue;
            }

            if (emitted >= limit)
            {
                break;
            }

            uint flags = entry.IsDirectory ? OdeTocFlagDir : OdeTocFlagFile;
            if (OdeAddTocEntry(ref position, flags, (uint)id, entry.Name))
            {
                emitted++;
            }
        }
    }

    private static bool OdeAddTocEntry(
        byte[] toc,
        ref int position,
        uint flags,
        uint id,
        string name)
    {
        byte[] nameBytes = Encoding.UTF8.GetBytes(name + "\0");
        if (nameBytes.Length > OdeTocNameLimit)
        {
            return false;
        }

        if (position + 12 + nameBytes.Length > OdeTransferSize)
        {
            return false;
        }

        OdeWriteBe32(toc, position, flags);
        position += 4;
        OdeWriteBe32(toc, position, id);
        position += 4;
        OdeWriteBe32(toc, position, (uint)nameBytes.Length);
        position += 4;
        nameBytes.CopyTo(toc, position);
        position += nameBytes.Length;
        return true;
    }

    private bool OdeAddTocEntry(ref int position, uint flags, uint id, string name)
    {
        return OdeAddTocEntry(_odeToc, ref position, flags, id, name);
    }

    private bool OdeTryFindTocPath(uint tocId, out string path, out bool isDirectory)
    {
        path = string.Empty;
        isDirectory = false;
        if (_odeRoot is null)
        {
            return false;
        }

        uint target = tocId & OdeTocEntryMask;
        if (target == OdeTocEntryMask)
        {
            path = OdeParentPath();
            isDirectory = true;
            return true;
        }

        if (target == 0)
        {
            path = _odeCurrent;
            isDirectory = true;
            return true;
        }

        foreach (OdeDirectoryEntry entry in OdeEnumerateCurrent())
        {
            if (entry.Id == target)
            {
                path = entry.Path;
                isDirectory = entry.IsDirectory;
                return true;
            }
        }

        return false;
    }

    private List<OdeDirectoryEntry> OdeEnumerateCurrent()
    {
        var entries = new List<OdeDirectoryEntry>();
        if (_odeCurrent.Length == 0)
        {
            return entries;
        }

        try
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(_odeCurrent))
            {
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(path);
                }
                catch (IOException)
                {
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }

                if ((attributes & FileAttributes.ReparsePoint) != FileAttributes.None)
                {
                    continue;
                }

                bool isDirectory = (attributes & FileAttributes.Directory) == FileAttributes.Directory;
                string name = Path.GetFileName(path);
                if (name.Length == 0 || name[0] == '.')
                {
                    continue;
                }

                if ((attributes & FileAttributes.Hidden) == FileAttributes.Hidden)
                {
                    continue;
                }

                if (!isDirectory && !OdeIsDiscImage(name))
                {
                    continue;
                }

                entries.Add(new OdeDirectoryEntry(path, name, isDirectory, 0));
            }
        }
        catch (IOException)
        {
            return entries;
        }
        catch (UnauthorizedAccessException)
        {
            return entries;
        }

        entries.Sort(static (left, right) =>
        {
            if (left.IsDirectory != right.IsDirectory)
            {
                return left.IsDirectory ? -1 : 1;
            }

            return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });

        uint id = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            id++;
            entries[i] = entries[i] with { Id = id };
        }

        return entries;
    }

    private static bool OdeIsDiscImage(string name)
    {
        foreach (string extension in OdeDiscExtensions)
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private string OdeParentPath()
    {
        if (_odeRoot is null || OdeCurrentIsRoot())
        {
            return _odeRoot ?? string.Empty;
        }

        string? parent = Path.GetDirectoryName(_odeCurrent);
        if (parent is null || !OdePathIsUnderRoot(parent))
        {
            return _odeRoot;
        }

        return parent;
    }

    private bool OdeCurrentIsRoot()
    {
        return _odeRoot is not null && OdePathsEqual(_odeCurrent, _odeRoot);
    }

    private bool OdePathIsUnderRoot(string path)
    {
        if (_odeRoot is null)
        {
            return false;
        }

        string root;
        string full;
        try
        {
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_odeRoot));
            full = Path.GetFullPath(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }

        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (full.Equals(root, comparison))
        {
            return true;
        }

        string prefix = Path.EndsInDirectorySeparator(root)
            ? root
            : root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, comparison);
    }

    private static bool OdePathsEqual(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            return left.Length == right.Length;
        }

        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string trimmedLeft = Path.TrimEndingDirectorySeparator(left);
        string trimmedRight = Path.TrimEndingDirectorySeparator(right);
        return trimmedLeft.Equals(trimmedRight, comparison);
    }

    private bool OdeTryResolveBufferName(int nameLength, out string path)
    {
        path = string.Empty;
        if (nameLength <= 0 || nameLength > OdeTransferSize)
        {
            return false;
        }

        int terminator = Array.IndexOf(_odeFileBuffer, (byte)0, 0, nameLength);
        int actualLength = terminator < 0 ? nameLength : terminator;
        if (actualLength == 0)
        {
            return false;
        }

        string name = Encoding.UTF8.GetString(_odeFileBuffer, 0, actualLength);
        return OdeTryResolveRelative(name, out path);
    }

    private bool OdeTryResolveRelative(string name, out string path)
    {
        path = string.Empty;
        if (!OdeIsSafeRelativePath(name))
        {
            return false;
        }

        try
        {
            string combined = Path.Combine(_odeCurrent, name.Replace('\\', '/'));
            path = Path.GetFullPath(combined);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }

        return OdeIsSafeHostPath(path);
    }

    private bool OdeIsSafeHostPath(string path)
    {
        if (!OdePathIsUnderRoot(path) || _odeRoot is null)
        {
            return false;
        }

        string root;
        string full;
        try
        {
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_odeRoot));
            full = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return false;
        }

        if (OdePathsEqual(full, root))
        {
            return true;
        }

        string relative = Path.GetRelativePath(root, full);
        string current = root;
        foreach (string component in relative.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, component);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (Exception exception) when (exception is FileNotFoundException
                or DirectoryNotFoundException)
            {
                // A create/open target may not exist yet; no deeper component can be a link.
                return true;
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                return false;
            }

            if ((attributes & FileAttributes.ReparsePoint) != FileAttributes.None)
            {
                return false;
            }

            try
            {
                FileSystemInfo info = (attributes & FileAttributes.Directory) != FileAttributes.None
                    ? new DirectoryInfo(current)
                    : new FileInfo(current);
                if (info.LinkTarget is not null)
                {
                    return false;
                }
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                return false;
            }
        }

        return true;
    }

    private static bool OdeIsSafeRelativePath(string name)
    {
        if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name))
        {
            return false;
        }

        int start = 0;
        for (var i = 0; i <= name.Length; i++)
        {
            if (i != name.Length && name[i] != '/' && name[i] != '\\')
            {
                continue;
            }

            int length = i - start;
            if (length == 0)
            {
                return false;
            }

            if (length == 1 && name[start] == '.')
            {
                return false;
            }

            if (length == 2 && name[start] == '.' && name[start + 1] == '.')
            {
                return false;
            }

            ReadOnlySpan<char> component = name.AsSpan(start, length);
            if (component.IndexOfAny(OdeInvalidNameChars) >= 0 || component.Contains(':'))
            {
                return false;
            }

            for (var j = start; j < i; j++)
            {
                if (char.IsControl(name[j]))
                {
                    return false;
                }
            }

            start = i + 1;
        }

        return true;
    }

    private static FileStream? OdeCreateStream(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static FileStream? OdeOpenStream(string path, bool write)
    {
        try
        {
            if (!write)
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }

            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
            catch (FileNotFoundException)
            {
                return new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private void OdeCloseFile()
    {
        _odeFile?.Dispose();
        _odeFile = null;
    }

    private void OdeResetWriteBuffer()
    {
        Array.Clear(_odeWriteBuffer);
        _odeWriteLength = 0;
        _odeWriteOverflow = false;
    }

    private uint OdeReadBe32(int index)
    {
        return ((uint)_command[index] << 24)
            | ((uint)_command[index + 1] << 16)
            | ((uint)_command[index + 2] << 8)
            | _command[index + 3];
    }

    private int OdeReadBe16(int index)
    {
        return (_command[index] << 8) | _command[index + 1];
    }

    private static void OdeWriteBe32(byte[] destination, int offset, uint value)
    {
        destination[offset] = (byte)(value >> 24);
        destination[offset + 1] = (byte)(value >> 16);
        destination[offset + 2] = (byte)(value >> 8);
        destination[offset + 3] = (byte)value;
    }

    private static void OdeWriteBe16(Span<byte> destination, ushort value)
    {
        destination[0] = (byte)(value >> 8);
        destination[1] = (byte)value;
    }

    private sealed record OdeDirectoryEntry(string Path, string Name, bool IsDirectory, uint Id);
}
