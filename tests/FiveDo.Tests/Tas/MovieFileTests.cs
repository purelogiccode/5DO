using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using FiveDo.Tas;

namespace FiveDo.Tests.Tas;

public sealed class MovieFileTests
{
    [Fact]
    public void Roundtrip_PreservesHeaderFramesAndState()
    {
        var header = new MovieHeader
        {
            GameName = "Test Game",
            GameId = "ABCD1234",
            DiscHash = "disc-hash",
            DiscFile = "test.chd",
            PatchSetHash = "patch-set-hash",
            BiosMd5 = "0123456789abcdef0123456789abcdef",
            BiosName = "Test BIOS",
            StartFrame = 120,
            Notes = "roundtrip",
            Options = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["armTiming"] = "Arm60Datasheet",
                ["cdSpeed"] = "X8",
            },
        };
        var frames = new List<byte[]>
        {
            new byte[] { 0x00, 0x48 },
            new byte[] { 0x80, 0x80, 0x01, 0x02 },
            Array.Empty<byte>(),
        };
        var state = new byte[] { 1, 2, 3, 4, 5 };
        var movie = new Movie(header, frames, state);
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            Movie loaded = MovieFile.Load(path);

            Assert.Equal(3, loaded.FrameCount);
            Assert.Equal("Test Game", loaded.Header.GameName);
            Assert.Equal("ABCD1234", loaded.Header.GameId);
            Assert.Equal("disc-hash", loaded.Header.DiscHash);
            Assert.Equal("test.chd", loaded.Header.DiscFile);
            Assert.Equal("patch-set-hash", loaded.Header.PatchSetHash);
            Assert.Equal(120, loaded.Header.StartFrame);
            Assert.Equal("roundtrip", loaded.Header.Notes);
            Assert.Equal("Arm60Datasheet", loaded.Header.Options!["armTiming"]);
            Assert.Equal("X8", loaded.Header.Options["cdSpeed"]);
            Assert.True(loaded.Header.HasState);
            Assert.Equal(state, loaded.State);
            for (var i = 0; i < frames.Count; i++)
            {
                Assert.Equal(frames[i], loaded.Frames[i]);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Roundtrip_PreservesEmulatedFrameSpan()
    {
        var header = new MovieHeader
        {
            StartFrame = 5,
            EmulatedFrames = 3,
        };
        var frames = new List<byte[]>
        {
            new byte[] { 0x00, 0x48 },
            new byte[] { 0x80, 0x80 },
        };
        var movie = new Movie(header, frames);
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            Movie loaded = MovieFile.Load(path);

            Assert.Equal(2, loaded.FrameCount);
            Assert.Equal(3, loaded.Header.EmulatedFrames);
            Assert.Equal(8, loaded.Header.EndFrame);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void EmptyMovie_Roundtrips()
    {
        var movie = new Movie(new MovieHeader { GameName = "Empty" }, []);
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            Movie loaded = MovieFile.Load(path);

            Assert.Empty(loaded.Frames);
            Assert.False(loaded.HasState);
            Assert.Equal(0, loaded.Header.FrameCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptPayload_IsRejected()
    {
        Movie movie = CreateSimpleMovie();
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            byte[] bytes = File.ReadAllBytes(path);
            bytes[^1] ^= 0xFF;
            File.WriteAllBytes(path, bytes);

            Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UnsupportedVersion_IsRejected()
    {
        Movie movie = CreateSimpleMovie();
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            byte[] bytes = File.ReadAllBytes(path);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8, 4), 99);
            File.WriteAllBytes(path, bytes);

            Assert.Throws<NotSupportedException>(() => MovieFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TrailingData_IsRejected()
    {
        Movie movie = CreateSimpleMovie();
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            using (var stream = new FileStream(path, FileMode.Append))
            {
                stream.WriteByte(0x55);
            }

            Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NotAMovie_IsRejected()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            File.WriteAllBytes(path, new byte[64]);
            Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptHeaderChecksum_IsRejected()
    {
        var movie = CreateSimpleMovie();
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            byte[] bytes = File.ReadAllBytes(path);
            bytes[52] ^= 0x01;
            File.WriteAllBytes(path, bytes);

            InvalidDataException exception = Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
            Assert.Contains("header checksum", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptStateChecksum_IsRejected()
    {
        var movie = new Movie(new MovieHeader { GameName = "State" }, [[0x00, 0x48]], [1, 2, 3, 4]);
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, movie);
            byte[] bytes = File.ReadAllBytes(path);
            bytes[^1] ^= 0xFF;
            File.WriteAllBytes(path, bytes);

            InvalidDataException exception = Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
            Assert.Contains("state checksum", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TruncatedAndInvalidLengthHeaders_AreRejected()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, CreateSimpleMovie());
            byte[] bytes = File.ReadAllBytes(path);

            File.WriteAllBytes(path, bytes[..10]);
            Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));

            byte[] badLength = [.. bytes];
            BinaryPrimitives.WriteInt32LittleEndian(badLength.AsSpan(12, 4), -1);
            File.WriteAllBytes(path, badLength);
            Assert.Throws<InvalidDataException>(() => MovieFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ParseFrames_RejectsADeclaredFrameCountLargerThanThePayloadBeforeAllocating()
    {
        byte[] header = Encoding.UTF8.GetBytes("""{"FormatVersion":1,"FrameCount":1000000}""");
        byte[] payload = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(payload, 1_000_000);
        byte[] compressed;
        using (var output = new MemoryStream())
        {
            using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            {
                brotli.Write(payload);
            }

            compressed = output.ToArray();
        }

        byte[] movie = new byte[MovieFormat.FileHeaderSize + header.Length + compressed.Length];
        MovieFormat.Magic.CopyTo(movie);
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(8), MovieFormat.Version);
        BinaryPrimitives.WriteInt32LittleEndian(movie.AsSpan(12), header.Length);
        BinaryPrimitives.WriteInt64LittleEndian(movie.AsSpan(16), compressed.Length);
        BinaryPrimitives.WriteInt64LittleEndian(movie.AsSpan(24), payload.Length);
        BinaryPrimitives.WriteInt64LittleEndian(movie.AsSpan(32), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(movie.AsSpan(40), MovieHash.Crc32(header));
        BinaryPrimitives.WriteUInt32LittleEndian(movie.AsSpan(44), MovieHash.Crc32(compressed));
        header.CopyTo(movie, MovieFormat.FileHeaderSize);
        compressed.CopyTo(movie, MovieFormat.FileHeaderSize + header.Length);

        Assert.Throws<InvalidDataException>(() => MovieFile.Read(new MemoryStream(movie)));
    }

    [Fact]
    public void Save_ReplacesAnExistingFileAtomically()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            MovieFile.Save(path, CreateSimpleMovie());
            MovieFile.Save(path, new Movie(new MovieHeader { GameName = "Second" }, [[0x01]]));

            Movie loaded = MovieFile.Load(path);
            Assert.Equal("Second", loaded.Header.GameName);
            Assert.Single(loaded.Frames);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Movie CreateSimpleMovie()
    {
        return new Movie(
            new MovieHeader { GameName = "Simple", StartFrame = 7 },
            [[0x00, 0x48], [0x80, 0x80]]);
    }
}
