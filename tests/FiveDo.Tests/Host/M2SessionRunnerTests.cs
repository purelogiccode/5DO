using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host.M2;
using FiveDo.M2;

namespace FiveDo.Tests.Host;

public sealed class M2SessionRunnerTests
{
    [Fact]
    public void Runner_PauseIsAcknowledgedAndReferenceCountedAndInvokePreservesPause()
    {
        string directory = CreateTempDirectory();
        try
        {
            using M2LoadedMedia media = CreateMedia(directory);
            using var session = new M2Session(media);
            using var runner = new M2SessionRunner(session);
            RunPauseInvokeScenario(runner);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Runner_FaultMarksStoppedAndPauseReturnsFalse()
    {
        string directory = CreateTempDirectory();
        try
        {
            using M2LoadedMedia media = CreateMedia(directory);
            using var session = new M2Session(media);
            using var runner = new M2SessionRunner(session, audioSink: new ThrowingAudioSink());
            RunFaultScenario(runner);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void RunPauseInvokeScenario(M2SessionRunner runner)
    {
        Assert.False(runner.Pause());

        runner.Start();
        Assert.True(
            WaitUntil(() => runner.Fields >= 1 && runner.IsRunning),
            "The synthetic M2 runner did not produce a field: " + runner.Fault);

        Assert.True(runner.Pause());
        Assert.True(runner.IsPaused);
        long pausedFields = runner.Fields;
        Thread.Sleep(60);
        Assert.Equal(pausedFields, runner.Fields);

        Assert.True(runner.Pause());
        runner.Resume();
        Thread.Sleep(60);
        Assert.True(runner.IsPaused);
        Assert.Equal(pausedFields, runner.Fields);

        var invoked = false;
        runner.Invoke(_ => invoked = true);
        Assert.True(invoked);
        Assert.True(runner.IsPaused);
        Assert.Equal(pausedFields, runner.Fields);

        runner.Resume();
        Assert.True(
            WaitUntil(() => runner.Fields > pausedFields),
            "The runner did not resume after the final Resume call.");

        bool invokedWhileRunning = false;
        bool pausedDuringInvoke = false;
        runner.Invoke(_ =>
        {
            invokedWhileRunning = true;
            pausedDuringInvoke = runner.IsPaused;
        });
        Assert.True(invokedWhileRunning);
        Assert.True(pausedDuringInvoke);

        long afterInvoke = runner.Fields;
        Assert.True(
            WaitUntil(() => runner.Fields > afterInvoke),
            "The runner did not resume after Invoke completed.");

        Assert.Throws<InvalidOperationException>(() => runner.Invoke(_ =>
        {
            throw new InvalidOperationException("action failed");
        }));

        long afterThrow = runner.Fields;
        Assert.True(
            WaitUntil(() => runner.Fields > afterThrow),
            "The runner did not resume after the Invoke action threw.");

        Assert.True(runner.StopAndWait());
        Assert.False(runner.IsRunning);
        Assert.False(runner.Pause());

        bool invokedAfterStop = false;
        runner.Invoke(_ => invokedAfterStop = true);
        Assert.True(invokedAfterStop);
    }

    private static void RunFaultScenario(M2SessionRunner runner)
    {
        var faulted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool? pauseDuringFault = null;
        runner.Faulted += (_, _) =>
        {
            pauseDuringFault = runner.Pause();
            _ = faulted.TrySetResult(true);
        };

        runner.Start();

        Assert.True(faulted.Task.Wait(TimeSpan.FromSeconds(5)), "The runner did not fault as expected.");
        Assert.NotNull(runner.Fault);
        Assert.False(runner.IsRunning);
        Assert.False(runner.Pause());
        Assert.False(pauseDuringFault);
    }

    private static M2LoadedMedia CreateMedia(string directory)
    {
        string zipPath = Path.Combine(directory, "polystar.zip");
        byte[] bootRom = new byte[0x400];
        for (int offset = 0; offset < bootRom.Length; offset += 4)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bootRom.AsSpan(offset, 4), 0x6000_0000u);
        }

        BinaryPrimitives.WriteUInt32BigEndian(bootRom.AsSpan(0x100, 4), 0x4800_0000u);
        using (FileStream stream = File.Create(zipPath))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "623b01.8q", bootRom);
            WriteEntry(archive, "93c46.7k", new byte[128]);
        }

        return M2MediaLoader.Load(zipPath, discPath: null, boardName: "polystar");
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] data)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using Stream stream = entry.Open();
        stream.Write(data);
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-m2-runner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static bool WaitUntil(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            Thread.Sleep(10);
        }

        return condition();
    }

    private sealed class ThrowingAudioSink : IM2AudioSink
    {
        public void Submit(ReadOnlySpan<short> samples)
        {
            _ = samples;
            throw new InvalidOperationException("Synthetic audio sink failure.");
        }
    }
}
