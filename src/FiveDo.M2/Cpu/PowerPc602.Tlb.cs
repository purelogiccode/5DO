using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FiveDo.Core;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private const int VtlbPageShift = 12;
    private const int VtlbEntryCount = 1 << (32 - VtlbPageShift);
    private const int VtlbDynamicEntries = 128;
    private const uint VtlbFlagsMask = 0xFF;
    private const uint VtlbFlagValid = 0x08;
    private const uint VtlbPermissionRead = 0;
    private const uint VtlbPermissionWrite = 1;
    private const uint VtlbPermissionFetch = 2;
    private const uint VtlbPermissionUserRead = 4;
    private const uint VtlbPermissionUserWrite = 5;

    private uint[]? _vtlbTable;
    private uint[]? _vtlbLive;
    private int _vtlbDynIndex;

    private void EnsureVtlb()
    {
        if (_vtlbTable is not null)
        {
            return;
        }

        _vtlbTable = new uint[VtlbEntryCount];
        _vtlbLive = new uint[VtlbDynamicEntries];
    }

    private uint VtlbGetEntry(uint pageIndex)
    {
        return _vtlbTable is null ? 0 : _vtlbTable[pageIndex];
    }

    private void FlushVtlbDynamic()
    {
        RefreshMemoryInlineKind();
        InvalidateProtectionOnlyCache();
        if (_vtlbTable is null || _vtlbLive is null)
        {
            return;
        }

        for (int i = 0; i < _vtlbLive.Length; i++)
        {
            if (_vtlbLive[i] != 0)
            {
                _vtlbTable[_vtlbLive[i] - 1] = 0;
                _vtlbLive[i] = 0;
            }
        }
    }

    private void VtlbFill(uint pageIndex, uint physicalAddress, uint intention)
    {
        if (PerformanceCounters is { } counters)
        {
            counters.VtlbRefills++;
        }

        EnsureVtlb();
        uint[] table = _vtlbTable!;
        uint[] live = _vtlbLive!;
        uint entry = table[pageIndex];
        if ((entry & VtlbFlagsMask) == 0)
        {
            int liveIndex = _vtlbDynIndex;
            _vtlbDynIndex++;
            if (_vtlbDynIndex >= VtlbDynamicEntries)
            {
                _vtlbDynIndex = 0;
            }

            if (live[liveIndex] != 0)
            {
                uint oldTableIndex = live[liveIndex] - 1;
                if ((table[oldTableIndex] & 0x80u) == 0)
                {
                    table[oldTableIndex] = 0;
                }
            }

            live[liveIndex] = pageIndex + 1;
            entry = (physicalAddress & 0xFFFF_F000u) | VtlbFlagValid;
        }

        entry |= 1u << (int)intention;
        table[pageIndex] = entry;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryFastValidatePoDataAccess(uint effectiveAddress, bool isWrite)
    {
        uint[]? cache = _poDtlbCache;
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
        if (isWrite && !protection)
        {
            return false;
        }

        bool key = (entry & PoCacheKeyBit) != 0;
        if (PerformanceCounters is { } counters)
        {
            counters.PoCacheFastHits++;
            if (key)
            {
                counters.PoCacheKeyHits++;
            }
            else
            {
                counters.PoCacheKeylessHits++;
            }
        }

        if (key)
        {
            int way = (entry & PoCacheWayBit) != 0 ? 1 : 0;
            uint bit = 1u << (int)((effectiveAddress >> 17) & 0xFu);
            if (way == 0)
            {
                _dtlbLruMask |= bit;
            }
            else
            {
                _dtlbLruMask &= ~bit;
            }
        }

        return true;
    }

    private uint TranslateDataAddress(uint effectiveAddress, bool isWrite)
    {
        if ((_msr & MsrDr) == 0)
        {
            return effectiveAddress;
        }

        M2CpuPerformanceCounters? counters = PerformanceCounters;
        if (counters is not null)
        {
            counters.DataTranslationRequests++;
        }

        if (IsProtectionOnlyMode())
        {
            M2CpuAccessType accessType = isWrite ? M2CpuAccessType.Write : M2CpuAccessType.Read;
            if (TryLookupProtectionOnlyCache(instruction: false, effectiveAddress, accessType))
            {
                return effectiveAddress;
            }

            if (counters is not null)
            {
                counters.DataTranslationSlowPaths++;
            }

            return TranslateAddress(effectiveAddress, accessType);
        }

        EnsureVtlb();
        uint intention = IsUserTranslationAccess()
            ? (isWrite ? VtlbPermissionUserWrite : VtlbPermissionUserRead)
            : (isWrite ? VtlbPermissionWrite : VtlbPermissionRead);
        uint pageIndex = effectiveAddress >> VtlbPageShift;
        uint bit = 1u << (int)intention;
        uint entry = _vtlbTable![pageIndex];
        if ((entry & bit) == 0)
        {
            if (counters is not null)
            {
                counters.DataTranslationSlowPaths++;
            }

            uint physical = TranslateAddress(
                effectiveAddress,
                isWrite ? M2CpuAccessType.Write : M2CpuAccessType.Read);
            VtlbFill(pageIndex, physical, intention);
            entry = _vtlbTable[pageIndex];
        }
        else if (counters is not null)
        {
            counters.VtlbFastHits++;
        }

        return (entry & 0xFFFF_F000u) | (effectiveAddress & 0x0000_0FFFu);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CheckAndRefillBlockTlb(DecodedBlock block, out bool recompile)
    {
        recompile = false;
        if (block.FetchGuardValid
            && block.FetchGuardSignature == _translationSignature
            && block.PoFetchGeneration == _poCacheGeneration)
        {
            if (block.PoFetchLruBit != 0)
            {
                if (block.PoFetchLruSet)
                {
                    _itlbLruMask |= block.PoFetchLruBit;
                }
                else
                {
                    _itlbLruMask &= ~block.PoFetchLruBit;
                }
            }

            return true;
        }

        return CheckAndRefillBlockTlbSlow(block, out recompile);
    }

    private bool CheckAndRefillBlockTlbSlow(DecodedBlock block, out bool recompile)
    {
        recompile = false;
        if (IsProtectionOnlyMode())
        {
            if (!TryLookupProtectionOnlyCache(instruction: true, block.StartPc, M2CpuAccessType.Fetch))
            {
                _ = TranslateAddress(block.StartPc, M2CpuAccessType.Fetch);
            }

            block.FetchGuardValid = true;
            block.FetchGuardSignature = _translationSignature;
            block.PoFetchGeneration = _poCacheGeneration;
            block.PoFetchLruBit = 0;
            uint[]? cache = _poItlbCache;
            if (cache is not null)
            {
                uint entry = cache[block.StartPc >> VtlbPageShift];
                if ((entry >> (int)PoCacheGenerationShift) == _poCacheGeneration
                    && (entry & PoCacheKeyBit) != 0)
                {
                    block.PoFetchLruBit = 1u << (int)((block.StartPc >> 17) & 0xFu);
                    block.PoFetchLruSet = (entry & PoCacheWayBit) == 0;
                }
            }

            return true;
        }

        EnsureVtlb();
        uint pageIndex = block.StartPc >> VtlbPageShift;
        uint current = _vtlbTable![pageIndex];
        uint cached = block.CachedTlbEntry;
        if (cached != 0 && current == cached)
        {
            return true;
        }

        uint old = current;
        uint physical = TranslateAddress(block.StartPc, M2CpuAccessType.Fetch);
        VtlbFill(pageIndex, physical, VtlbPermissionFetch);
        uint updated = _vtlbTable[pageIndex];
        if ((updated & (1u << (int)VtlbPermissionFetch)) == 0)
        {
            throw new CpuException(ExceptionItlbMiss, 0, block.StartPc);
        }

        if (old != 0)
        {
            recompile = true;
            return false;
        }

        // First fill of an empty slot: the handler re-dispatches to the
        // sequence entry. If the cached entry now matches, execution resumes
        // without recompiling; otherwise the second check exits to the
        // compiler.
        if (cached != 0 && updated == cached)
        {
            recompile = !_blocksByPc.ContainsKey(HashKey(block.Mode, block.StartPc));
            return !recompile;
        }

        recompile = true;
        return false;
    }

    private void SaveVtlb(IStateWriter writer)
    {
        writer.WriteInt32(_vtlbDynIndex);
        if (_vtlbLive is null)
        {
            for (int i = 0; i < VtlbDynamicEntries; i++)
            {
                writer.WriteUInt32(0);
            }

            writer.WriteInt32(0);
            return;
        }

        for (int i = 0; i < _vtlbLive.Length; i++)
        {
            writer.WriteUInt32(_vtlbLive[i]);
        }

        var livePages = new List<uint>(VtlbDynamicEntries);
        if (_vtlbTable is not null)
        {
            for (int i = 0; i < _vtlbLive.Length; i++)
            {
                if (_vtlbLive[i] != 0)
                {
                    uint pageIndex = _vtlbLive[i] - 1;
                    if (_vtlbTable[pageIndex] != 0 && !livePages.Contains(pageIndex))
                    {
                        livePages.Add(pageIndex);
                    }
                }
            }
        }

        writer.WriteInt32(livePages.Count);
        foreach (uint pageIndex in livePages)
        {
            writer.WriteUInt32(pageIndex);
            writer.WriteUInt32(_vtlbTable![pageIndex]);
        }
    }

    private void LoadVtlb(IStateReader reader)
    {
        _vtlbDynIndex = reader.ReadInt32();
        uint[] live = new uint[VtlbDynamicEntries];
        for (int i = 0; i < live.Length; i++)
        {
            live[i] = reader.ReadUInt32();
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > VtlbDynamicEntries)
        {
            throw new InvalidOperationException("Invalid VTLB entry count in CPU state.");
        }

        uint[] pages = new uint[count];
        uint[] values = new uint[count];
        for (int i = 0; i < count; i++)
        {
            pages[i] = reader.ReadUInt32();
            values[i] = reader.ReadUInt32();
            if (pages[i] >= VtlbEntryCount)
            {
                throw new InvalidOperationException("Invalid VTLB page index in CPU state.");
            }
        }

        EnsureVtlb();
        Array.Clear(_vtlbTable!);
        Array.Clear(_vtlbLive!);
        Array.Copy(live, _vtlbLive!, live.Length);
        for (int i = 0; i < count; i++)
        {
            _vtlbTable![pages[i]] = values[i];
        }
    }
}
