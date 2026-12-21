using System;
using System.IO;
using System.Net.Sockets;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host.Debugging;
using FiveDo.Host.Osd;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Hosts the opt-in loopback ARM60 GDB stub for the running machine.
/// </summary>
public partial class MainWindow
{
    private ArmGdbStub? _gdbStub;
    private int _gdbStubPort;

    private void ApplyGdbStubSettings()
    {
        if (!_settings.GdbStubEnabled || _machine is null || _runner is null || !_gameSession.IsRunning)
        {
            StopGdbStub();
            return;
        }

        if (_gdbStub is not null
            && !_gdbStub.IsStopped
            && ReferenceEquals(_gdbStub.Machine, _machine)
            && _gdbStubPort == _settings.GdbStubPort
            && ReferenceEquals(_runner.DebugStub, _gdbStub))
        {
            return;
        }

        StopGdbStub();
        try
        {
            var stub = new ArmGdbStub(_machine);
            stub.Start(_settings.GdbStubPort);
            _gdbStub = stub;
            _gdbStubPort = _settings.GdbStubPort;
            _runner.DebugStub = stub;
            _logger.ForCategory(LogCategory.Host).Information(
                "ARM60 GDB stub listening on {Endpoint}.",
                stub.Endpoint);
        }
        catch (Exception exception) when (exception is SocketException
            or IOException
            or InvalidOperationException
            or UnauthorizedAccessException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "The ARM GDB stub could not start on 127.0.0.1:{Port}.",
                _settings.GdbStubPort);
            StatusText.Text =
                $"GDB stub could not start on port {_settings.GdbStubPort}: {exception.Message}";
            ShowOsd(
                $"GDB stub could not start on port {_settings.GdbStubPort}.",
                OsdSeverity.Warning);
        }
    }

    private void StopGdbStub()
    {
        if (_runner is not null
            && _gdbStub is not null
            && ReferenceEquals(_runner.DebugStub, _gdbStub))
        {
            _runner.DebugStub = null;
        }

        if (_gdbStub is null)
        {
            return;
        }

        _gdbStub.Dispose();
        _logger.ForCategory(LogCategory.Host).Information("ARM60 GDB stub stopped.");
        _gdbStub = null;
        _gdbStubPort = 0;
    }
}
