using System;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const int ArchTlbSetCount = 16;
    private const int ArchTlbWayCount = 2;
    private const int ArchTlbEntryCount = ArchTlbSetCount * ArchTlbWayCount;

    private const uint SrKeySupervisor = 0x4000_0000;
    private const uint SrKeyUser = 0x2000_0000;
    private const uint SrNoExecute = 0x1000_0000;
    private const uint SrDirectStore = 0x8000_0000;

    private struct ArchTlbEntry
    {
        public bool Valid;
        public bool ProtectionOnly;
        public ulong Tag;
        public uint Data;
    }

    private readonly ArchTlbEntry[] _itlb = new ArchTlbEntry[ArchTlbEntryCount];
    private readonly ArchTlbEntry[] _dtlb = new ArchTlbEntry[ArchTlbEntryCount];
    private readonly uint[] _tgpr = new uint[4];
    private const uint PoCacheGenerationShift = 4;
    private const uint PoCacheMaxGeneration = 0x0FFF_FFFFu;
    private const uint PoCacheProtectionBit = 0x1u;
    private const uint PoCacheWayBit = 0x2u;
    private const uint PoCacheKeyBit = 0x4u;

    private uint _itlbLruMask;
    private uint _dtlbLruMask;
    private uint[]? _poItlbCache;
    private uint[]? _poDtlbCache;
    private uint _poCacheGeneration = 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsProtectionOnlyMode()
    {
        return (_spr[SprHid0] & 0x80u) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsUserTranslationAccess()
    {
        return (_msr & MsrPr) != 0;
    }

    private void ResetMmuState()
    {
        Array.Clear(_itlb);
        Array.Clear(_dtlb);
        Array.Clear(_tgpr);
        _itlbLruMask = 0;
        _dtlbLruMask = 0;
    }

    private void SwapTgpr()
    {
        for (int i = 0; i < _tgpr.Length; i++)
        {
            (_gpr[i], _tgpr[i]) = (_tgpr[i], _gpr[i]);
        }
    }

    private void SetMsr(uint value)
    {
        uint oldMsr = _msr;
        bool oldTgpr = (oldMsr & MsrTgpr) != 0;
        bool newTgpr = (value & MsrTgpr) != 0;
        _msr = value;
        UpdateCurrentMode();
        if (oldTgpr != newTgpr)
        {
            SwapTgpr();
        }

        if (((oldMsr ^ value) & (MsrIr | MsrDr | MsrPr | MsrAp602)) != 0)
        {
            FlushVtlbDynamic();
        }

        if (((oldMsr ^ value) & (MsrIr | MsrDr | MsrPr)) != 0)
        {
            UpdateTranslationSignature();
        }
    }

    private static uint KeyMaskForAccess(bool user)
    {
        return user ? SrKeyUser : SrKeySupervisor;
    }

    private static int GetArchTlbSet(uint effectiveAddress, bool protectionOnly)
    {
        return protectionOnly
            ? (int)((effectiveAddress >> 17) & 0xFu)
            : (int)((effectiveAddress >> 12) & 0xFu);
    }

    private int GetTlbLruWay(bool instruction, int set)
    {
        uint mask = instruction ? _itlbLruMask : _dtlbLruMask;
        return (int)((mask >> set) & 1u);
    }

    private void SetTlbLruWay(bool instruction, int set, int nextWay)
    {
        uint bit = 1u << set;
        if (instruction)
        {
            _itlbLruMask = nextWay != 0 ? _itlbLruMask | bit : _itlbLruMask & ~bit;
        }
        else
        {
            _dtlbLruMask = nextWay != 0 ? _dtlbLruMask | bit : _dtlbLruMask & ~bit;
        }
    }

    private void InvalidateProtectionOnlyCache()
    {
        _poCacheGeneration++;
        if (_poCacheGeneration <= PoCacheMaxGeneration)
        {
            return;
        }

        _poCacheGeneration = 1;
        if (_poItlbCache is not null)
        {
            Array.Clear(_poItlbCache);
        }

        if (_poDtlbCache is not null)
        {
            Array.Clear(_poDtlbCache);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryLookupProtectionOnlyCache(
        bool instruction,
        uint effectiveAddress,
        M2CpuAccessType accessType)
    {
        uint[]? cache = instruction ? _poItlbCache : _poDtlbCache;
        if (cache is null)
        {
            return false;
        }

        uint entry = cache[effectiveAddress >> VtlbPageShift];
        if ((entry >> (int)PoCacheGenerationShift) != _poCacheGeneration)
        {
            return false;
        }

        bool protection = (entry & PoCacheProtectionBit) != 0;

        if (PerformanceCounters is { } counters)
        {
            counters.PoCacheFastHits++;
            if ((entry & PoCacheKeyBit) != 0)
            {
                counters.PoCacheKeyHits++;
            }
            else
            {
                counters.PoCacheKeylessHits++;
            }
        }
        bool key = (entry & PoCacheKeyBit) != 0;
        if (key)
        {
            int way = (entry & PoCacheWayBit) != 0 ? 1 : 0;
            SetTlbLruWay(
                instruction,
                GetArchTlbSet(effectiveAddress, protectionOnly: true),
                1 - way);
        }

        if (instruction)
        {
            if (protection)
            {
                throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
            }

            return true;
        }

        if (accessType == M2CpuAccessType.Write && !protection)
        {
            throw new CpuException(
                ExceptionDsi,
                DsisrProtected | DsisrStore,
                effectiveAddress);
        }

        return true;
    }

    private void FillProtectionOnlyCache(
        bool instruction,
        uint effectiveAddress,
        bool key,
        bool protection,
        int way)
    {
        if (_poItlbCache is null)
        {
            _poItlbCache = new uint[VtlbEntryCount];
            _poDtlbCache = new uint[VtlbEntryCount];
            RefreshMemoryInlineKind();
        }

        uint flags = (protection ? PoCacheProtectionBit : 0u)
            | (way != 0 ? PoCacheWayBit : 0u)
            | (key ? PoCacheKeyBit : 0u);
        uint entry = (_poCacheGeneration << (int)PoCacheGenerationShift) | flags;
        if (instruction)
        {
            _poItlbCache[effectiveAddress >> VtlbPageShift] = entry;
        }
        else
        {
            _poDtlbCache![effectiveAddress >> VtlbPageShift] = entry;
        }
    }

    private bool TryLookupProtectionOnlyTlb(
        bool instruction,
        uint effectiveAddress,
        out uint protection,
        out int way)
    {
        protection = 0;
        way = -1;
        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.TlbLookups++;
        }

        uint sr0 = _sr[0];
        ulong tag = ((ulong)(sr0 & 0x00FF_FFFFu) << 11) | (effectiveAddress >> 21);
        int set = GetArchTlbSet(effectiveAddress, protectionOnly: true);
        ArchTlbEntry[] tlb = instruction ? _itlb : _dtlb;
        int baseIndex = set << 1;
        for (int candidate = 0; candidate < ArchTlbWayCount; candidate++)
        {
            ref ArchTlbEntry entry = ref tlb[baseIndex + candidate];
            if (entry.Valid && entry.ProtectionOnly && entry.Tag == tag)
            {
                protection = entry.Data;
                way = candidate;
                if (counters is not null)
                {
                    counters.TlbHits++;
                }

                return true;
            }
        }

        if (counters is not null)
        {
            counters.TlbMisses++;
        }

        return false;
    }

    private bool TryLookupNormalTlb(
        bool instruction,
        uint effectiveAddress,
        out ArchTlbEntry entry,
        out int way)
    {
        entry = default;
        way = -1;
        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.TlbLookups++;
        }

        uint segment = _sr[(effectiveAddress >> 28) & 0xF];
        ulong tag = ((ulong)(segment & 0x00FF_FFFFu) << 16)
            | ((effectiveAddress >> 12) & 0xFFFFu);
        int set = GetArchTlbSet(effectiveAddress, protectionOnly: false);
        ArchTlbEntry[] tlb = instruction ? _itlb : _dtlb;
        int baseIndex = set << 1;
        for (int candidate = 0; candidate < ArchTlbWayCount; candidate++)
        {
            ref ArchTlbEntry candidateEntry = ref tlb[baseIndex + candidate];
            if (candidateEntry.Valid && !candidateEntry.ProtectionOnly && candidateEntry.Tag == tag)
            {
                entry = candidateEntry;
                way = candidate;
                if (counters is not null)
                {
                    counters.TlbHits++;
                }

                return true;
            }
        }

        if (counters is not null)
        {
            counters.TlbMisses++;
        }

        return false;
    }

    private static bool GetProtectionBit(uint protection, uint effectiveAddress)
    {
        int page = (int)((effectiveAddress >> 12) & 0x1Fu);
        return ((protection >> (31 - page)) & 1u) != 0;
    }

    private CpuException CreateTlbMissException(M2CpuAccessType accessType, uint effectiveAddress)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.TlbMissExceptions++;
        }

        int vector = accessType switch
        {
            M2CpuAccessType.Fetch => ExceptionItlbMiss,
            M2CpuAccessType.Write => ExceptionDtlbMissStore,
            _ => ExceptionDtlbMissLoad,
        };
        uint dsisr = DsisrNotFound | (accessType == M2CpuAccessType.Write ? DsisrStore : 0);
        return new CpuException(vector, dsisr, effectiveAddress);
    }

    private uint TranslateProtectionOnly(
        uint effectiveAddress,
        M2CpuAccessType accessType,
        bool fetch)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.PoSlowPathCalls++;
        }

        uint sr0 = _sr[0];
        bool key = (sr0 & KeyMaskForAccess(IsUserTranslationAccess())) != 0;
        if (!key)
        {
            FillProtectionOnlyCache(
                fetch,
                effectiveAddress,
                key: false,
                protection: !fetch,
                way: 0);
            return effectiveAddress;
        }

        if (!TryLookupProtectionOnlyTlb(fetch, effectiveAddress, out uint protection, out int way))
        {
            throw CreateTlbMissException(accessType, effectiveAddress);
        }

        SetTlbLruWay(fetch, GetArchTlbSet(effectiveAddress, protectionOnly: true), 1 - way);
        bool protectionBit = GetProtectionBit(protection, effectiveAddress);
        FillProtectionOnlyCache(
            fetch,
            effectiveAddress,
            key: true,
            protectionBit,
            way);
        if (fetch)
        {
            if (protectionBit)
            {
                throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
            }

            return effectiveAddress;
        }

        if (accessType == M2CpuAccessType.Write && !protectionBit)
        {
            throw new CpuException(ExceptionDsi, DsisrProtected | DsisrStore, effectiveAddress);
        }

        return effectiveAddress;
    }

    private uint TranslateNormalPage(
        uint effectiveAddress,
        M2CpuAccessType accessType,
        bool fetch,
        bool user)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.NormalPageSlowPathCalls++;
        }

        uint segment = _sr[(effectiveAddress >> 28) & 0xF];
        if (fetch && (segment & SrNoExecute) != 0)
        {
            throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
        }

        if ((segment & SrDirectStore) != 0)
        {
            if (fetch)
            {
                throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
            }

            throw new CpuException(
                ExceptionDsi,
                DsisrDirectStore | (accessType == M2CpuAccessType.Write ? DsisrStore : 0),
                effectiveAddress);
        }

        if (!TryLookupNormalTlb(fetch, effectiveAddress, out ArchTlbEntry entry, out int way))
        {
            throw CreateTlbMissException(accessType, effectiveAddress);
        }

        SetTlbLruWay(fetch, GetArchTlbSet(effectiveAddress, protectionOnly: false), 1 - way);
        int segmentKey = (segment & KeyMaskForAccess(user)) != 0 ? 1 : 0;
        if (fetch)
        {
            if ((entry.Data & 0x400u) != 0)
            {
                throw new CpuException(ExceptionIsi, DsisrNoExecute, effectiveAddress);
            }

            if (!PageAccessAllowed(accessType, segmentKey, entry.Data & 3u))
            {
                throw new CpuException(ExceptionIsi, DsisrProtected, effectiveAddress);
            }
        }
        else
        {
            if (!PageAccessAllowed(accessType, segmentKey, entry.Data & 3u))
            {
                throw new CpuException(
                    ExceptionDsi,
                    DsisrProtected | (accessType == M2CpuAccessType.Write ? DsisrStore : 0),
                    effectiveAddress);
            }

            if (accessType == M2CpuAccessType.Write && (entry.Data & 0x80u) == 0)
            {
                throw new CpuException(ExceptionDtlbMissStore, DsisrNotFound | DsisrStore, effectiveAddress)
                {
                    TlbWay = way,
                };
            }
        }

        return (entry.Data & 0xFFFF_F000u) | (effectiveAddress & 0xFFFu);
    }

    private void PopulateTlbMissState(
        bool instruction,
        uint effectiveAddress,
        int explicitWay,
        out bool key,
        out int way)
    {
        bool protectionOnly = IsProtectionOnlyMode();
        uint segment = protectionOnly
            ? _sr[0]
            : _sr[(effectiveAddress >> 28) & 0xF];
        key = (segment & KeyMaskForAccess(IsUserTranslationAccess())) != 0;
        int set = GetArchTlbSet(effectiveAddress, protectionOnly);
        way = explicitWay >= 0 ? explicitWay : GetTlbLruWay(instruction, set);

        uint compare = 0x8000_0000u
            | ((segment & 0x00FF_FFFFu) << 7)
            | ((effectiveAddress >> 22) & 0x3Fu);
        uint sdr1 = _spr[SprSdr1];
        uint hashBase = sdr1 & 0xFFFF_0000u;
        uint hashMask = ((sdr1 & 0x1FFu) << 16) | 0xFFFFu;
        uint hash = (segment & 0x7FFFFu) ^ ((effectiveAddress >> 12) & 0xFFFFu);
        _spr[SprHash1] = hashBase | ((hash << 6) & hashMask);
        _spr[SprHash2] = hashBase | (((~hash) << 6) & hashMask);
        if (instruction)
        {
            _spr[SprImiss603] = effectiveAddress;
            _spr[SprIcmp603] = compare;
        }
        else
        {
            _spr[SprDmiss603] = effectiveAddress;
            _spr[SprDcmp603] = compare;
        }
    }

    private void ExecuteTlbLoad(uint effectiveAddress, bool instruction)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.SoftwareTlbRefills++;
        }

        bool protectionOnly = IsProtectionOnlyMode();
        int set = GetArchTlbSet(effectiveAddress, protectionOnly);
        int way = (_spr[SprSrr1] & Srr1Way) != 0 ? 1 : 0;
        var entry = new ArchTlbEntry
        {
            Valid = true,
            ProtectionOnly = protectionOnly,
        };
        if (protectionOnly)
        {
            uint sr0 = _sr[0];
            entry.Tag = ((ulong)(sr0 & 0x00FF_FFFFu) << 11) | (effectiveAddress >> 21);
            entry.Data = _spr[SprRpa603];
        }
        else
        {
            uint compare = _spr[instruction ? SprIcmp603 : SprDcmp603];
            uint vsid = (compare >> 7) & 0x00FF_FFFFu;
            uint pageIndex = ((compare & 0x3Fu) << 10) | ((effectiveAddress >> 12) & 0x3FFu);
            entry.Tag = ((ulong)vsid << 16) | pageIndex;
            entry.Data = _spr[SprRpa603];
        }

        ArchTlbEntry[] tlb = instruction ? _itlb : _dtlb;
        tlb[(set << 1) | way] = entry;
        SetTlbLruWay(instruction, set, 1 - way);
        OnArchitecturalTlbChanged();
    }

    private void InvalidateArchitecturalTlb(uint effectiveAddress)
    {
        int set = GetArchTlbSet(effectiveAddress, IsProtectionOnlyMode());
        int baseIndex = set << 1;
        _itlb[baseIndex] = default;
        _itlb[baseIndex + 1] = default;
        _dtlb[baseIndex] = default;
        _dtlb[baseIndex + 1] = default;
        FlushVtlbDynamic();
        if (_effectiveCodePages.Contains(effectiveAddress >> VtlbPageShift))
        {
            BumpTranslationGeneration();
        }
        else
        {
            UpdateTranslationSignature();
        }
    }

    private void OnArchitecturalTlbChanged()
    {
        FlushVtlbDynamic();
        if (_effectiveCodePages.Count > 0)
        {
            BumpTranslationGeneration();
        }
        else
        {
            UpdateTranslationSignature();
        }
    }

    private bool IsEsaEnabledAt(uint pc)
    {
        int transpriv = IsUserTranslationAccess() ? 0 : 1;
        for (int bat = 0; bat < 4; bat++)
        {
            uint upper = _spr[SprIbat0U + (uint)(2 * bat)];
            if (((upper >> transpriv) & 1) == 0)
            {
                continue;
            }

            uint mask = (~upper << 15) & 0xFFFE_0000u;
            if ((pc & mask) != (upper & mask))
            {
                continue;
            }

            uint lower = _spr[SprIbat0U + (uint)(2 * bat + 1)];
            return (lower & 0x200u) != 0;
        }

        if (IsProtectionOnlyMode())
        {
            uint sebr = _spr[SprSebr602];
            if (((sebr ^ pc) & 0xFFFE_0000u) != 0)
            {
                return false;
            }

            int index = (int)((pc >> 12) & 0x1Fu);
            uint ser = _spr[SprSer602];
            return (ser & (0x8000_0000u >> index)) != 0;
        }

        if (TryLookupNormalTlb(instruction: true, pc, out ArchTlbEntry entry, out _))
        {
            return (entry.Data & 0x200u) != 0;
        }

        return false;
    }

    private void SaveMmuState(IStateWriter writer)
    {
        writer.WriteUInt32(_itlbLruMask);
        writer.WriteUInt32(_dtlbLruMask);
        WriteArchTlbEntries(writer, _itlb);
        WriteArchTlbEntries(writer, _dtlb);
        for (int i = 0; i < _tgpr.Length; i++)
        {
            writer.WriteUInt32(_tgpr[i]);
        }
    }

    private void LoadMmuState(IStateReader reader)
    {
        _itlbLruMask = reader.ReadUInt32();
        _dtlbLruMask = reader.ReadUInt32();
        ReadArchTlbEntries(reader, _itlb);
        ReadArchTlbEntries(reader, _dtlb);
        for (int i = 0; i < _tgpr.Length; i++)
        {
            _tgpr[i] = reader.ReadUInt32();
        }

        InvalidateProtectionOnlyCache();
    }

    private static void WriteArchTlbEntries(IStateWriter writer, ArchTlbEntry[] entries)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            ArchTlbEntry entry = entries[i];
            writer.WriteBoolean(entry.Valid);
            writer.WriteBoolean(entry.ProtectionOnly);
            writer.WriteUInt64(entry.Tag);
            writer.WriteUInt32(entry.Data);
        }
    }

    private static void ReadArchTlbEntries(IStateReader reader, ArchTlbEntry[] entries)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i] = new ArchTlbEntry
            {
                Valid = reader.ReadBoolean(),
                ProtectionOnly = reader.ReadBoolean(),
                Tag = reader.ReadUInt64(),
                Data = reader.ReadUInt32(),
            };
        }
    }
}
