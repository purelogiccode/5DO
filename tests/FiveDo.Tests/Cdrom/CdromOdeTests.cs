using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FiveDo.Cdrom;
using FiveDo.Core;

namespace FiveDo.Tests.Cdrom;

public sealed class CdromOdeTests
{
    [Fact]
    public void ExtendedId_ReturnsTheOdeIdentityWhenARootIsConfigured()
    {
        using var root = new TempDirectory();
        var cd = new CdromDevice { OdeRoot = root.Path };

        Send(cd, 0x93);

        byte[] status = ReadStatus(cd, 12);
        Assert.Equal(0x93, status[0]);
        Assert.Equal(
            new byte[]
            {
                0x01,
                (byte)'L',
                (byte)'O',
                (byte)'C',
                (byte)'O',
                (byte)'D',
                (byte)'E',
                1,
                1,
                0,
            },
            status.AsSpan(1, 10).ToArray());
        Assert.NotEqual(0, status[11] & 0x01);
    }

    [Fact]
    public void ExtendedId_KeepsTheLegacyResponseWithoutARoot()
    {
        var cd = new CdromDevice();

        Send(cd, 0x93);

        byte[] status = ReadStatus(cd, 4);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0xE3 }, status);
        Assert.False(cd.OdeSaveStateBlocked);
    }

    [Fact]
    public void ReadTocList_ListsDirectoriesBeforeDiscImages()
    {
        using var root = new TempDirectory();
        File.WriteAllBytes(Path.Combine(root.Path, "b.iso"), [0]);
        File.WriteAllBytes(Path.Combine(root.Path, "a.cue"), [0]);
        File.WriteAllText(Path.Combine(root.Path, "notes.txt"), "x");
        File.WriteAllBytes(Path.Combine(root.Path, ".hidden.iso"), [0]);
        Directory.CreateDirectory(Path.Combine(root.Path, "sub"));

        var cd = new CdromDevice { OdeRoot = root.Path };
        Send(cd, 0xD1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        byte[] status = ReadStatus(cd, 2);
        Assert.Equal(0xD1, status[0]);

        byte[] toc = ReadData(cd, 2048);
        OdeEntryList entries = OdeEntryList.Parse(toc);
        Assert.Equal(3, entries.Count);
        Assert.Equal("sub", entries[0].Name);
        Assert.True(entries[0].IsDirectory);
        Assert.Equal(1u, entries[0].Id);
        Assert.Equal("a.cue", entries[1].Name);
        Assert.False(entries[1].IsDirectory);
        Assert.Equal(2u, entries[1].Id);
        Assert.Equal("b.iso", entries[2].Name);
        Assert.Equal(3u, entries[2].Id);
        Assert.Equal(0x0F, (int)cd.GetPoll());
    }

    [Fact]
    public void ChangeToc_EntersAChildDirectoryAndReturnsToTheRoot()
    {
        using var root = new TempDirectory();
        string child = Path.Combine(root.Path, "sub");
        Directory.CreateDirectory(child);
        File.WriteAllBytes(Path.Combine(child, "disc.iso"), [0]);
        File.WriteAllBytes(Path.Combine(root.Path, "root.iso"), [0]);

        var cd = new CdromDevice { OdeRoot = root.Path };

        Send(cd, 0xC0, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00);
        Assert.Equal(2, ReadStatus(cd, 2).Length);
        Assert.Equal(child, cd.OdeCurrentPath, StringComparer.OrdinalIgnoreCase);

        Send(cd, 0xD1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        _ = ReadStatus(cd, 2);
        OdeEntryList childEntries = OdeEntryList.Parse(ReadData(cd, 2048));
        Assert.Equal(2, childEntries.Count);
        Assert.Equal("..", childEntries[0].Name);
        Assert.True(childEntries[0].IsDirectory);
        Assert.Equal("disc.iso", childEntries[1].Name);

        Send(cd, 0xC0, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00);
        _ = ReadStatus(cd, 2);
        Assert.Equal(root.Path, cd.OdeCurrentPath, StringComparer.OrdinalIgnoreCase);

        Send(cd, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        _ = ReadStatus(cd, 2);
        Assert.Equal(root.Path, cd.OdeCurrentPath, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadTocWindow_ReturnsSixteenBytesOfTheCurrentToc()
    {
        using var root = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(root.Path, "alpha"));
        File.WriteAllBytes(Path.Combine(root.Path, "beta.iso"), [0]);

        var cd = new CdromDevice { OdeRoot = root.Path };
        Send(cd, 0xC1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        byte[] status = ReadStatus(cd, 18);
        Assert.Equal(0xC1, status[0]);
        byte[] window = status.AsSpan(1, 16).ToArray();
        Assert.Equal(0x00000002u, ReadBe32(window, 0));
        Assert.Equal(1u, ReadBe32(window, 4));
        Assert.Equal(6u, ReadBe32(window, 8));
        Assert.Equal("alph", Encoding.UTF8.GetString(window, 12, 4));

        Send(cd, 0xC1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C);
        status = ReadStatus(cd, 18);
        window = status.AsSpan(1, 16).ToArray();
        Assert.Equal("alpha\0", Encoding.UTF8.GetString(window, 0, 6));
    }

    [Fact]
    public void AddPlaylist_ThenLaunch_ArmsRestartOnlyAfterTheStatusDrains()
    {
        using var root = new TempDirectory();
        string disc = Path.Combine(root.Path, "disc.iso");
        File.WriteAllBytes(disc, [0]);

        var cd = new CdromDevice { OdeRoot = root.Path };
        Send(cd, 0xC4, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00);
        byte[] addStatus = ReadStatus(cd, 4);
        Assert.Equal(0xC4, addStatus[0]);
        Assert.Equal(1, addStatus[1]);
        Assert.Equal(1, addStatus[2]);

        Send(cd, 0xC5);
        Assert.False(cd.OdeRestartPending);
        Assert.True(cd.TrayOpen);

        byte[] launchStatus = ReadStatus(cd, 2);
        Assert.Equal(0xC5, launchStatus[0]);
        Assert.NotEqual(0, launchStatus[1] & 0x01);
        Assert.True(cd.OdeRestartPending);
        Assert.False(cd.TrayOpen);
        Assert.True(cd.DiscPresent);
        Assert.NotEqual(0, cd.DriveStatus & 0x20);

        Assert.True(cd.TryConsumeOdeRestartRequest(out string path));
        Assert.Equal(disc, path, StringComparer.OrdinalIgnoreCase);
        Assert.False(cd.OdeRestartPending);
        Assert.False(cd.TryConsumeOdeRestartRequest(out _));
    }

    [Fact]
    public void CreateWriteSeekRead_RoundTripsThroughTheGuestFileBuffer()
    {
        using var root = new TempDirectory();
        var cd = new CdromDevice { OdeRoot = root.Path };

        WriteFileName(cd, "save.dat");
        Send(cd, 0xE0, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00);
        byte[] create = ReadStatus(cd, 3);
        Assert.Equal(0xE0, create[0]);
        Assert.Equal(1, create[1]);

        WriteBufferWord(cd, 0, (byte)'5', (byte)'D', (byte)'O', (byte)'!');
        Send(cd, 0xE4, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00);
        byte[] write = ReadStatus(cd, 4);
        Assert.Equal(0xE4, write[0]);
        Assert.Equal(0x00, write[1]);
        Assert.Equal(0x04, write[2]);

        Send(cd, 0xE2, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        _ = ReadStatus(cd, 2);

        Send(cd, 0xE3, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00);
        byte[] read = ReadStatus(cd, 4);
        Assert.Equal(0xE3, read[0]);
        Assert.Equal(0x00, read[1]);
        Assert.Equal(0x04, read[2]);

        Send(cd, 0xE7);
        byte[] dataStatus = ReadStatus(cd, 2);
        Assert.Equal(0xE7, dataStatus[0]);
        byte[] data = ReadData(cd, 2048);
        Assert.Equal("5DO!", Encoding.ASCII.GetString(data, 0, 4));

        Send(cd, 0xE5);
        _ = ReadStatus(cd, 2);
        Assert.Equal([0x35, 0x44, 0x4F, 0x21], File.ReadAllBytes(Path.Combine(root.Path, "save.dat")));
    }

    [Fact]
    public void FileCommands_RejectTraversalAndAbsolutePaths()
    {
        using var root = new TempDirectory();
        using var outside = new TempDirectory();
        string escaped = Path.Combine(outside.Path, "escaped.dat");
        var cd = new CdromDevice { OdeRoot = root.Path };

        WriteFileName(cd, "../escaped.dat");
        Send(cd, 0xE0, 0x00, 0x0F, 0x00, 0x00, 0x00, 0x00);
        Assert.Equal(0, ReadStatus(cd, 3)[1]);

        WriteFileName(cd, escaped);
        Send(cd, 0xE1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        Send(cd, 0xE0, 0x00, (byte)escaped.Length, 0x00, 0x00, 0x00, 0x00);
        Assert.Equal(0, ReadStatus(cd, 3)[1]);

        Assert.False(File.Exists(escaped));
        Assert.False(File.Exists(Path.Combine(root.Path, "escaped.dat")));
    }

    [Fact]
    public void FastBufferSend_CopiesDataFifoBytesIntoTheFileBuffer()
    {
        using var root = new TempDirectory();
        var cd = new CdromDevice { OdeRoot = root.Path };

        foreach (byte value in "ABCD"u8)
        {
            cd.SetData(value);
        }

        Send(cd, 0xE8);
        _ = ReadStatus(cd, 2);

        Send(cd, 0xE7);
        _ = ReadStatus(cd, 2);
        byte[] data = ReadData(cd, 2048);
        Assert.Equal("ABCD", Encoding.ASCII.GetString(data, 0, 4));
    }

    [Fact]
    public void StatusOnlyResponses_RaisePollStatusUntilTheStatusDrains()
    {
        using var root = new TempDirectory();
        var cd = new CdromDevice { OdeRoot = root.Path };

        Send(cd, 0xC3);
        Assert.NotEqual(0, cd.Poll & 0x10);
        Assert.True(cd.FiqPending);
        Assert.Equal(0xC3, ReadStatus(cd, 2)[0]);
        Assert.Equal(0, cd.Poll & 0x10);
        Assert.False(cd.FiqPending);

        Send(cd, 0xE5);
        Assert.NotEqual(0, cd.Poll & 0x10);
        Assert.True(cd.FiqPending);
        Assert.Equal(0xE5, ReadStatus(cd, 2)[0]);
        Assert.False(cd.FiqPending);
    }

    [Fact]
    public void SaveState_IsBlockedAfterAnOdeCommandUntilTheSessionResets()
    {
        using var root = new TempDirectory();
        var cd = new CdromDevice { OdeRoot = root.Path };
        cd.Save(new StateWriter());

        Send(cd, 0x93);
        _ = ReadStatus(cd, 12);
        Assert.True(cd.OdeSaveStateBlocked);
        Assert.Throws<InvalidStateException>(() => cd.Save(new StateWriter()));

        cd.OdeRoot = root.Path;
        Assert.False(cd.OdeSaveStateBlocked);
        cd.Save(new StateWriter());
    }

    [Fact]
    public void LoadState_ClearsTheOdeBlockAndResetsTheSession()
    {
        using var root = new TempDirectory();
        var writer = new StateWriter();
        var source = new CdromDevice { OdeRoot = root.Path };
        source.Save(writer);
        byte[] state = writer.WrittenSpan.ToArray();

        var cd = new CdromDevice { OdeRoot = root.Path };
        Send(cd, 0x93);
        _ = ReadStatus(cd, 12);

        cd.Load(new StateReader(state));

        Assert.False(cd.OdeSaveStateBlocked);
        Assert.Equal(root.Path, cd.OdeCurrentPath, StringComparer.OrdinalIgnoreCase);
    }

    private static void WriteFileName(CdromDevice cd, string name)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(name);
        for (var index = 0; index < bytes.Length; index += 4)
        {
            int remaining = Math.Min(4, bytes.Length - index);
            byte b0 = bytes[index];
            byte b1 = remaining > 1 ? bytes[index + 1] : (byte)0;
            byte b2 = remaining > 2 ? bytes[index + 2] : (byte)0;
            byte b3 = remaining > 3 ? bytes[index + 3] : (byte)0;
            WriteBufferWord(cd, index / 4, b0, b1, b2, b3);
        }
    }

    private static void WriteBufferWord(CdromDevice cd, int wordOffset, byte b0, byte b1, byte b2, byte b3)
    {
        Send(
            cd,
            0xE6,
            (byte)(wordOffset >> 8),
            (byte)wordOffset,
            b0,
            b1,
            b2,
            b3);
        _ = ReadStatus(cd, 2);
    }

    private static void Send(CdromDevice device, params byte[] command)
    {
        foreach (byte value in command)
        {
            device.SetCommand(value);
        }

        for (var i = command.Length; i < 7; i++)
        {
            device.SetCommand(0);
        }
    }

    private static byte[] ReadStatus(CdromDevice device, int count)
    {
        var status = new byte[count];
        for (var i = 0; i < count; i++)
        {
            status[i] = (byte)device.GetStatus();
        }

        return status;
    }

    private static byte[] ReadData(CdromDevice device, int count)
    {
        var data = new byte[count];
        for (var i = 0; i < count; i++)
        {
            data[i] = (byte)device.GetData();
        }

        return data;
    }

    private static uint ReadBe32(ReadOnlySpan<byte> source, int offset)
    {
        return ((uint)source[offset] << 24)
            | ((uint)source[offset + 1] << 16)
            | ((uint)source[offset + 2] << 8)
            | source[offset + 3];
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = Directory.CreateTempSubdirectory("5do-ode-").FullName;
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed class OdeEntryList
    {
        private OdeEntryList(int count)
        {
            Count = count;
        }

        public int Count { get; }

        public OdeEntry this[int index] => _entries[index];

        private readonly List<OdeEntry> _entries = [];

        public static OdeEntryList Parse(ReadOnlySpan<byte> toc)
        {
            var entries = new List<OdeEntry>();
            int position = 0;
            while (position + 12 <= toc.Length)
            {
                uint flags = ReadBe32(toc, position);
                if (flags == 0xFFFFFFFF)
                {
                    break;
                }

                uint id = ReadBe32(toc, position + 4);
                int nameLength = (int)ReadBe32(toc, position + 8);
                position += 12;
                if (nameLength <= 0 || position + nameLength > toc.Length)
                {
                    break;
                }

                string name = Encoding.UTF8.GetString(toc.Slice(position, nameLength - 1));
                position += nameLength;
                entries.Add(new OdeEntry(name, (flags & 2) != 0, id));
            }

            var result = new OdeEntryList(entries.Count);
            result._entries.AddRange(entries);
            return result;
        }
    }

    private sealed record OdeEntry(string Name, bool IsDirectory, uint Id);
}
