namespace FiveDo.Core;

/// <summary>
/// Save-state format constants.
/// </summary>
public static class StateFormat
{
    /// <summary>ASCII magic <c>TDO1</c> stored as a little-endian 32-bit value.</summary>
    public const uint Magic = 0x314F4454;

    /// <summary>Current save-state format version.</summary>
    /// <remarks>
    /// Version 3 adds header feature flags and an up-front section table. Version 4 adds the
    /// active game patch-set hash after the disc hash. Versions 1-3 remain readable; a
    /// version 4 state reports an empty patch-set hash when it was written without patches.
    /// </remarks>
    public const ushort Version = 4;

    /// <summary>Oldest save-state format version this build can read.</summary>
    public const ushort MinSupportedVersion = 1;

    /// <summary>Size of a section header in bytes.</summary>
    public const int SectionHeaderSize = 12;

    /// <summary>Size of the CRC trailer that follows each section payload.</summary>
    public const int SectionCrcSize = 4;

    /// <summary>Header flag that marks a v3 feature-flags word after the frame count.</summary>
    public const ushort HeaderFlagFeatureFlags = 1;

    /// <summary>Header flag that marks a v3 section table after the frame count.</summary>
    public const ushort HeaderFlagSectionTable = 2;

    /// <summary>All header flags understood by this build.</summary>
    public const ushort HeaderFlagAll = HeaderFlagFeatureFlags | HeaderFlagSectionTable;

    /// <summary>The state records the machine-options section.</summary>
    public const uint FeatureOptionsSnapshot = 1;

    /// <summary>The state declares its section table in the header.</summary>
    public const uint FeatureSectionTable = 2;

    /// <summary>Large section payloads were eligible for Brotli compression.</summary>
    public const uint FeatureCompressedSections = 4;

    /// <summary>The options section records the video region.</summary>
    public const uint FeatureVideoRegion = 8;

    /// <summary>At least one section is marked unchecked (transient rewind snapshots only).</summary>
    public const uint FeatureUncheckedSections = 16;

    /// <summary>All feature flags understood by this build.</summary>
    public const uint FeatureAll =
        FeatureOptionsSnapshot
        | FeatureSectionTable
        | FeatureCompressedSections
        | FeatureVideoRegion
        | FeatureUncheckedSections;

    /// <summary>Upper bound on declared sections accepted from a state header.</summary>
    public const int MaxSectionTableEntries = 4096;

    /// <summary>Section flag that marks a Brotli-compressed payload.</summary>
    public const ushort SectionFlagCompressed = 1;

    /// <summary>Section flag that marks a payload whose CRC trailer is zero and not validated.</summary>
    /// <remarks>
    /// Used only for transient in-memory snapshots (the rewind history), where the payload is
    /// written and read by the same process and the CRC cost would be paid on the emulation
    /// thread. Persisted states always carry and validate a CRC.
    /// </remarks>
    public const ushort SectionFlagUnchecked = 2;

    /// <summary>Payload size at or above which the writer attempts compression.</summary>
    public const int CompressionThreshold = 4096;

    /// <summary>Bytes of uncompressed-length prefix stored ahead of a compressed section payload.</summary>
    public const int CompressedSectionPrefixSize = 4;

    /// <summary>Largest uncompressed section payload accepted by the reader.</summary>
    public const int MaxUncompressedSectionLength = 64 * 1024 * 1024;

    /// <summary>Checks whether a state-file version is readable by this build.</summary>
    /// <param name="version">Format version from the file header.</param>
    /// <returns><see langword="true"/> when the version is supported.</returns>
    public static bool IsSupportedVersion(ushort version)
    {
        return version >= MinSupportedVersion && version <= Version;
    }
}
