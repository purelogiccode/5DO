using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace FiveDo.M2.Cpu;

public sealed partial class PowerPc602
{
    private delegate int JitBlockDelegate(PowerPc602 cpu);

    private enum JitKind : byte
    {
        None,
        Addi,
        Addis,
        Mulli,
        Add,
        Mullw,
        RotateLeftImmediate,
        Ori,
        Oris,
        Xori,
        Xoris,
        AndiDot,
        AndisDot,
        CompareImm,
        CompareReg,
        Mfcr,
        BinaryLogic,
        Ext,
        BranchConditional,
        Branch,
        RegisterBranch,
        CrLogical,
        Sc,
        Rfi,
        Mtmsr,
        Mfmsr,
        NoOp,
        Memory,
        Handler,
    }

    private enum JitMemoryInlineKind : byte
    {
        None,
        Identity,
        ProtectionOnly,
    }

    private struct JitSpec
    {
        public JitKind Kind;
        public uint Raw;
        public bool Aux1;
        public bool Aux2;
        public byte CallSignature;
        public byte Operation;
        public byte MemorySize;
        public bool MemorySigned;
        public bool MemoryStore;
        public bool MemoryUpdate;
        public bool MemoryIndexed;
        public MethodInfo? Method;
    }

    private static readonly FieldInfo JitGprField = GetJitField("_gpr");
    private static readonly FieldInfo JitFastRamField = GetJitField("_fastRam");
    private static readonly FieldInfo JitRamCodePageFlagsField = GetJitField("_ramCodePageFlags");
    private static readonly FieldInfo JitRamDataField = typeof(M2Memory).GetField("_data", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(M2Memory).FullName, "_data");
    private static readonly MethodInfo JitValidatePoDataAccessMethod = GetJitMethod(nameof(TryFastValidatePoDataAccess), typeof(uint), typeof(bool));
    private static readonly FieldInfo JitCrField = GetJitField("_cr");
    private static readonly FieldInfo JitSprField = GetJitField("_spr");
    private static readonly FieldInfo JitLastBranchTakenField = GetJitField("_lastBranchTaken");
    private static readonly FieldInfo JitPcField = GetJitField("_pc");
    private static readonly FieldInfo JitInstructionsExecutedField = GetJitField("_instructionsExecuted");
    private static readonly FieldInfo JitPendingCyclesField = GetJitField("_pendingCycles");
    private static readonly FieldInfo JitMsrField = GetJitField("_msr");
    private static readonly MethodInfo JitPreFlushSlowSprMethod = GetJitMethod(nameof(JitPreFlushSlowSpr), typeof(uint), typeof(int));
    private static readonly MethodInfo JitAfterMemoryMethod = GetJitMethod(nameof(JitAfterMemory), typeof(uint));
    private static readonly MethodInfo JitAfterBranchMethod = GetJitMethod(nameof(JitAfterBranch), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitCanContinueSelfLoopMethod = GetJitMethod(nameof(JitCanContinueSelfLoop), typeof(uint));
    private static readonly MethodInfo JitAfterSequenceMethod = GetJitMethod(nameof(JitAfterSequence), typeof(uint));
    private static readonly MethodInfo JitAfterMtmsrMethod = GetJitMethod(nameof(JitAfterMtmsr), typeof(uint));
    private static readonly MethodInfo JitExecuteScMethod = GetJitMethod(nameof(JitExecuteSc), typeof(uint));
    private static readonly MethodInfo JitExecuteRfiMethod = GetJitMethod(nameof(JitExecuteRfi), typeof(uint));
    private static readonly MethodInfo JitAfterRfiMethod = GetJitMethod(nameof(JitAfterRfi));
    private static readonly MethodInfo JitGroup1FMethod = GetJitMethod(nameof(ExecuteGroup1F), typeof(uint));
    private static readonly MethodInfo JitSetMsrMethod = GetJitMethod(nameof(SetMsr), typeof(uint));

    private static readonly MethodInfo JitSetCrFieldCompareMethod = GetJitMethod(nameof(SetCrFieldCompare), typeof(int), typeof(bool), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitSetCr0FromResultMethod = GetJitMethod(nameof(SetCr0FromResult), typeof(uint));
    private static readonly MethodInfo JitCountLeadingZerosMethod = GetJitStaticMethod(nameof(CountLeadingZeros), typeof(uint));
    private static readonly MethodInfo JitSubficMethod = GetJitMethod(nameof(ExecuteSubfic), typeof(uint));
    private static readonly MethodInfo JitAddicMethod = GetJitMethod(nameof(ExecuteAddic), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitRlwimiMethod = GetJitMethod(nameof(ExecuteRlwimi), typeof(uint));
    private static readonly MethodInfo JitRlwnmMethod = GetJitMethod(nameof(ExecuteRlwnm), typeof(uint));
    private static readonly MethodInfo JitAddMethod = GetJitMethod(nameof(ExecuteAdd), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitAddcMethod = GetJitMethod(nameof(ExecuteAddc), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitAddeMethod = GetJitMethod(nameof(ExecuteAdde), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitAddzeMethod = GetJitMethod(nameof(ExecuteAddze), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitAddmeMethod = GetJitMethod(nameof(ExecuteAddme), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSubfMethod = GetJitMethod(nameof(ExecuteSubf), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSubfcMethod = GetJitMethod(nameof(ExecuteSubfc), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSubfeMethod = GetJitMethod(nameof(ExecuteSubfe), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSubfzeMethod = GetJitMethod(nameof(ExecuteSubfze), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSubfmeMethod = GetJitMethod(nameof(ExecuteSubfme), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitNegMethod = GetJitMethod(nameof(ExecuteNeg), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitMulhwMethod = GetJitMethod(nameof(ExecuteMulhw), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitMulhwuMethod = GetJitMethod(nameof(ExecuteMulhwu), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitMullwMethod = GetJitMethod(nameof(ExecuteMullw), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitDivwuMethod = GetJitMethod(nameof(ExecuteDivwu), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitDivwMethod = GetJitMethod(nameof(ExecuteDivw), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitSlwMethod = GetJitMethod(nameof(ExecuteSlw), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitSrwMethod = GetJitMethod(nameof(ExecuteSrw), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitSrawMethod = GetJitMethod(nameof(ExecuteSraw), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitSrawiMethod = GetJitMethod(nameof(ExecuteSrawi), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitMtcrfMethod = GetJitMethod(nameof(ExecuteMtcrf), typeof(uint));
    private static readonly MethodInfo JitLoadByteMethod = GetJitMethod(nameof(ExecuteLoadByte), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitLoadByteIndexedMethod = GetJitMethod(nameof(ExecuteLoadByteIndexed), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitLoadHalfMethod = GetJitMethod(nameof(ExecuteLoadHalf), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitLoadHalfIndexedMethod = GetJitMethod(nameof(ExecuteLoadHalfIndexed), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitLoadWordMethod = GetJitMethod(nameof(ExecuteLoadWord), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitLoadWordIndexedMethod = GetJitMethod(nameof(ExecuteLoadWordIndexed), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreByteMethod = GetJitMethod(nameof(ExecuteStoreByte), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreByteIndexedMethod = GetJitMethod(nameof(ExecuteStoreByteIndexed), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreHalfMethod = GetJitMethod(nameof(ExecuteStoreHalf), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreHalfIndexedMethod = GetJitMethod(nameof(ExecuteStoreHalfIndexed), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreWordMethod = GetJitMethod(nameof(ExecuteStoreWord), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitStoreWordIndexedMethod = GetJitMethod(nameof(ExecuteStoreWordIndexed), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitLoadMultipleMethod = GetJitMethod(nameof(ExecuteLoadMultiple), typeof(uint));
    private static readonly MethodInfo JitStoreMultipleMethod = GetJitMethod(nameof(ExecuteStoreMultiple), typeof(uint));
    private static readonly MethodInfo JitLoadStringImmediateMethod = GetJitMethod(nameof(ExecuteLoadStringWordImmediate), typeof(uint));
    private static readonly MethodInfo JitLoadStringIndexedMethod = GetJitMethod(nameof(ExecuteLoadStringWordIndexed), typeof(uint));
    private static readonly MethodInfo JitStoreStringImmediateMethod = GetJitMethod(nameof(ExecuteStoreStringWordImmediate), typeof(uint));
    private static readonly MethodInfo JitStoreStringIndexedMethod = GetJitMethod(nameof(ExecuteStoreStringWordIndexed), typeof(uint));
    private static readonly MethodInfo JitLoadFloatSingleMethod = GetJitMethod(nameof(ExecuteLoadFloatSingle), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitLoadFloatDoubleMethod = GetJitMethod(nameof(ExecuteLoadFloatDouble), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitStoreFloatSingleMethod = GetJitMethod(nameof(ExecuteStoreFloatSingle), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitStoreFloatDoubleMethod = GetJitMethod(nameof(ExecuteStoreFloatDouble), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitStoreFloatIntegerIndexedMethod = GetJitMethod(nameof(ExecuteStoreFloatIntegerIndexed), typeof(uint));
    private static readonly MethodInfo JitGroup3BMethod = GetJitMethod(nameof(ExecuteGroup3B), typeof(uint));
    private static readonly MethodInfo JitGroup3FMethod = GetJitMethod(nameof(ExecuteGroup3F), typeof(uint));
    private static readonly MethodInfo JitBranchConditionalMethod = GetJitMethod(nameof(ExecuteBranchConditional), typeof(uint), typeof(uint), typeof(bool), typeof(bool));
    private static readonly MethodInfo JitGroup13Method = GetJitMethod(nameof(ExecuteGroup13), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitMfsprMethod = GetJitMethod(nameof(ExecuteMfspr), typeof(uint));
    private static readonly MethodInfo JitMtsprMethod = GetJitMethod(nameof(ExecuteMtspr), typeof(uint));
    private static readonly MethodInfo JitMftbMethod = GetJitMethod(nameof(ExecuteMftb), typeof(uint));

    private static FieldInfo GetJitField(string name)
    {
        return typeof(PowerPc602).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(typeof(PowerPc602).FullName, name);
    }

    private static MethodInfo GetJitMethod(string name, params Type[] parameters)
    {
        return typeof(PowerPc602).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, binder: null, parameters, modifiers: null)
            ?? throw new MissingMethodException(typeof(PowerPc602).FullName, name);
    }

    private static MethodInfo GetJitStaticMethod(string name, params Type[] parameters)
    {
        return typeof(PowerPc602).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic, binder: null, parameters, modifiers: null)
            ?? throw new MissingMethodException(typeof(PowerPc602).FullName, name);
    }

    private static bool IsJitSupported(uint raw)
    {
        return TryClassifyJit(raw, out _);
    }

    private static bool TryClassifyJit(uint raw, out JitSpec spec)
    {
        spec = new JitSpec { Raw = raw, Kind = JitKind.None };
        uint opcode = raw >> 26;

        bool rc = (raw & 1) != 0;
        switch (opcode)
        {
            case 0x07:
                spec.Kind = JitKind.Mulli;
                return true;
            case 0x08:
                spec = Handler(JitSpecFor(raw, JitKind.Handler), JitSubficMethod, 0, false, false, false, false);
                return true;
            case 0x0A:
                spec.Kind = JitKind.CompareImm;
                spec.Aux1 = false;
                return true;
            case 0x0B:
                spec.Kind = JitKind.CompareImm;
                spec.Aux1 = true;
                return true;
            case 0x0C:
            case 0x0D:
                spec = Handler(JitSpecFor(raw, JitKind.Handler), JitAddicMethod, 1, opcode == 0x0D, false, opcode == 0x0D, false);
                return true;
            case 0x0E:
                spec.Kind = JitKind.Addi;
                return true;
            case 0x0F:
                spec.Kind = JitKind.Addis;
                return true;
            case 0x10:
                spec.Kind = JitKind.BranchConditional;
                return true;
            case 0x11:
                spec.Kind = JitKind.Sc;
                return true;
            case 0x12:
                spec.Kind = JitKind.Branch;
                return true;
            case 0x13:
                {
                    uint xo13 = (raw >> 1) & 0x3FF;
                    if (xo13 == 0x000 || IsCrLogicalXo(xo13))
                    {
                        spec.Kind = JitKind.CrLogical;
                        return true;
                    }

                    if (xo13 is 0x010 or 0x210)
                    {
                        spec.Kind = JitKind.RegisterBranch;
                        return true;
                    }

                    if (xo13 == 0x032)
                    {
                        spec.Kind = JitKind.Rfi;
                        return true;
                    }

                    if (xo13 == 0x096)
                    {
                        spec.Kind = JitKind.NoOp;
                        return true;
                    }

                    return false;
                }

            case 0x14:
                spec = Handler(JitSpecFor(raw, JitKind.Handler), JitRlwimiMethod, 0, false, false, rc, false);
                return true;
            case 0x15:
                spec.Kind = JitKind.RotateLeftImmediate;
                return true;
            case 0x17:
                spec = Handler(JitSpecFor(raw, JitKind.Handler), JitRlwnmMethod, 0, false, false, rc, false);
                return true;
            case 0x18:
                spec.Kind = JitKind.Ori;
                return true;
            case 0x19:
                spec.Kind = JitKind.Oris;
                return true;
            case 0x1A:
                spec.Kind = JitKind.Xori;
                return true;
            case 0x1B:
                spec.Kind = JitKind.Xoris;
                return true;
            case 0x1C:
                spec.Kind = JitKind.AndiDot;
                return true;
            case 0x1D:
                spec.Kind = JitKind.AndisDot;
                return true;
            case 0x1F:
                return TryClassifyJitGroup31(raw, ref spec, rc);
            case 0x20:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadWordMethod, 1, false, false, 4, false, false, false, false);
                return true;
            case 0x21:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadWordMethod, 1, true, false, 4, false, false, true, false);
                return true;
            case 0x22:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadByteMethod, 1, false, false, 1, false, false, false, false);
                return true;
            case 0x23:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadByteMethod, 1, true, false, 1, false, false, true, false);
                return true;
            case 0x24:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreWordMethod, 1, false, false, 4, false, true, false, false);
                return true;
            case 0x25:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreWordMethod, 1, true, false, 4, false, true, true, false);
                return true;
            case 0x26:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreByteMethod, 1, false, false, 1, false, true, false, false);
                return true;
            case 0x27:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreByteMethod, 1, true, false, 1, false, true, true, false);
                return true;
            case 0x28:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfMethod, 2, false, false, 2, false, false, false, false);
                return true;
            case 0x29:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfMethod, 2, true, false, 2, false, false, true, false);
                return true;
            case 0x2A:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfMethod, 2, false, true, 2, true, false, false, false);
                return true;
            case 0x2B:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfMethod, 2, true, true, 2, true, false, true, false);
                return true;
            case 0x2C:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreHalfMethod, 1, false, false, 2, false, true, false, false);
                return true;
            case 0x2D:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreHalfMethod, 1, true, false, 2, false, true, true, false);
                return true;
            case 0x2E:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadMultipleMethod, 0, false, false, false, false);
                return true;
            case 0x2F:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreMultipleMethod, 0, false, false, false, false);
                return true;
            case 0x30:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatSingleMethod, 2, false, false, false, false);
                return true;
            case 0x31:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatSingleMethod, 2, true, false, false, false);
                return true;
            case 0x32:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatDoubleMethod, 2, false, false, false, false);
                return true;
            case 0x33:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatDoubleMethod, 2, true, false, false, false);
                return true;
            case 0x34:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatSingleMethod, 2, false, false, false, false);
                return true;
            case 0x35:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatSingleMethod, 2, true, false, false, false);
                return true;
            case 0x36:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatDoubleMethod, 2, false, false, false, false);
                return true;
            case 0x37:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatDoubleMethod, 2, true, false, false, false);
                return true;
            case 0x3B:
                {
                    uint xo3b = (raw >> 1) & 0x1F;
                    if (xo3b is not (0x12 or 0x14 or 0x15 or 0x18 or 0x19 or 0x1C or 0x1D or 0x1E or 0x1F))
                    {
                        return false;
                    }

                    spec = Handler(JitSpecFor(raw, JitKind.Handler), JitGroup3BMethod, 0, false, false, rc, false);
                    return true;
                }
            case 0x3F:
                return TryClassifyJitGroup3F(raw, ref spec);
            default:
                return false;
        }
    }

    private static bool TryClassifyJitGroup31(uint raw, ref JitSpec spec, bool rc)
    {
        uint xo = (raw >> 1) & 0x3FF;
        bool oe = (xo & 0x200) != 0;
        switch (xo)
        {
            case 0x092:
                spec.Kind = JitKind.Mtmsr;
                return true;
            case 0x053:
                spec.Kind = JitKind.Mfmsr;
                return true;
            case 0x153:
                spec = Handler(spec, JitMfsprMethod, 0, false, false, false, false);
                return true;
            case 0x173:
                spec = Handler(spec, JitMftbMethod, 0, false, false, false, false);
                return true;
            case 0x1D3:
                spec = Handler(spec, JitMtsprMethod, 0, false, false, false, false);
                return true;

            case 0x036:
            case 0x056:
            case 0x0F6:
            case 0x116:
            case 0x256:
            case 0x356:
            case 0x1D6:
            case 0x236:
                spec.Kind = JitKind.NoOp;
                return true;
            case 0x096:
            case 0x200:
            case 0x253:
            case 0x293:
            case 0x254:
            case 0x274:
            case 0x3D2:
            case 0x3D6:
            case 0x3F2:
            case 0x3F6:
                spec = Handler(spec, JitGroup1FMethod, 0, false, false, false, false);
                return true;
            case 0x04B:
                spec = Handler(spec, JitMulhwMethod, 1, rc, false, rc, false);
                return true;
            case 0x00B:
                spec = Handler(spec, JitMulhwuMethod, 1, rc, false, rc, false);
                return true;
            case 0x0EB:
                if (!oe)
                {
                    spec.Kind = JitKind.Mullw;
                    spec.Aux1 = rc;
                    return true;
                }

                spec = Handler(spec, JitMullwMethod, 2, oe, rc, rc, false);
                return true;
            case 0x2EB:
                spec = Handler(spec, JitMullwMethod, 2, oe, rc, rc, false);
                return true;
            case 0x1CB:
            case 0x3CB:
                spec = Handler(spec, JitDivwuMethod, 2, oe, rc, rc, false);
                return true;
            case 0x1EB:
            case 0x3EB:
                spec = Handler(spec, JitDivwMethod, 2, oe, rc, rc, false);
                return true;
            case 0x10A:
                spec.Kind = JitKind.Add;
                spec.Aux1 = rc;
                return true;
            case 0x30A:
                spec = Handler(spec, JitAddMethod, 2, oe, rc, rc, false);
                return true;
            case 0x028:
            case 0x228:
                spec = Handler(spec, JitSubfMethod, 2, oe, rc, rc, false);
                return true;
            case 0x00A:
            case 0x20A:
                spec = Handler(spec, JitAddcMethod, 2, oe, rc, rc, false);
                return true;
            case 0x008:
            case 0x208:
                spec = Handler(spec, JitSubfcMethod, 2, oe, rc, rc, false);
                return true;
            case 0x08A:
            case 0x28A:
                spec = Handler(spec, JitAddeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x088:
            case 0x288:
                spec = Handler(spec, JitSubfeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x0CA:
            case 0x2CA:
                spec = Handler(spec, JitAddzeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x0EA:
            case 0x2EA:
                spec = Handler(spec, JitAddmeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x0C8:
            case 0x2C8:
                spec = Handler(spec, JitSubfzeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x0E8:
            case 0x2E8:
                spec = Handler(spec, JitSubfmeMethod, 2, oe, rc, rc, false);
                return true;
            case 0x068:
            case 0x268:
                spec = Handler(spec, JitNegMethod, 2, oe, rc, rc, false);
                return true;
            case 0x000:
                spec.Kind = JitKind.CompareReg;
                spec.Aux1 = true;
                return true;
            case 0x020:
                spec.Kind = JitKind.CompareReg;
                spec.Aux1 = false;
                return true;
            case 0x01C:
            case 0x03C:
            case 0x1BC:
            case 0x19C:
            case 0x13C:
            case 0x1DC:
            case 0x07C:
            case 0x11C:
                spec.Kind = JitKind.BinaryLogic;
                spec.Aux1 = rc;
                spec.Operation = xo switch
                {
                    0x01C => 0,
                    0x03C => 1,
                    0x1BC => 2,
                    0x19C => 3,
                    0x13C => 4,
                    0x1DC => 5,
                    0x07C => 6,
                    _ => 7,
                };
                return true;
            case 0x018:
                spec = Handler(spec, JitSlwMethod, 1, rc, false, rc, false);
                return true;
            case 0x218:
                spec = Handler(spec, JitSrwMethod, 1, rc, false, rc, false);
                return true;
            case 0x318:
                spec = Handler(spec, JitSrawMethod, 1, rc, false, rc, false);
                return true;
            case 0x338:
                spec = Handler(spec, JitSrawiMethod, 1, rc, false, rc, false);
                return true;
            case 0x01A:
            case 0x3BA:
            case 0x39A:
                spec.Kind = JitKind.Ext;
                spec.Aux1 = rc;
                spec.Operation = xo switch
                {
                    0x01A => 0,
                    0x3BA => 1,
                    _ => 2,
                };
                return true;
            case 0x013:
                spec.Kind = JitKind.Mfcr;
                return true;
            case 0x090:
                spec = Handler(spec, JitMtcrfMethod, 0, false, false, ((raw >> 12) & 0xFF) != 0, false);
                return true;
            case 0x057:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadByteIndexedMethod, 1, false, false, 1, false, false, false, true);
                return true;
            case 0x077:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadByteIndexedMethod, 1, true, false, 1, false, false, true, true);
                return true;
            case 0x117:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfIndexedMethod, 2, false, false, 2, false, false, false, true);
                return true;
            case 0x137:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfIndexedMethod, 2, true, false, 2, false, false, true, true);
                return true;
            case 0x157:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfIndexedMethod, 2, false, true, 2, true, false, false, true);
                return true;
            case 0x177:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadHalfIndexedMethod, 2, true, true, 2, true, false, true, true);
                return true;
            case 0x017:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadWordIndexedMethod, 1, false, false, 4, false, false, false, true);
                return true;
            case 0x037:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: false), JitLoadWordIndexedMethod, 1, true, false, 4, false, false, true, true);
                return true;
            case 0x0D7:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreByteIndexedMethod, 1, false, false, 1, false, true, false, true);
                return true;
            case 0x0F7:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreByteIndexedMethod, 1, true, false, 1, false, true, true, true);
                return true;
            case 0x197:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreHalfIndexedMethod, 1, false, false, 2, false, true, false, true);
                return true;
            case 0x1B7:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreHalfIndexedMethod, 1, true, false, 2, false, true, true, true);
                return true;
            case 0x097:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreWordIndexedMethod, 1, false, false, 4, false, true, false, true);
                return true;
            case 0x0B7:
                spec = MemorySpec(JitSpecFor(raw, JitKind.Memory, memory: true, store: true), JitStoreWordIndexedMethod, 1, true, false, 4, false, true, true, true);
                return true;
            case 0x217:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatSingleMethod, 2, false, true, false, false);
                return true;
            case 0x237:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatSingleMethod, 2, true, true, false, false);
                return true;
            case 0x257:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatDoubleMethod, 2, false, true, false, false);
                return true;
            case 0x277:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadFloatDoubleMethod, 2, true, true, false, false);
                return true;
            case 0x297:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatSingleMethod, 2, false, true, false, false);
                return true;
            case 0x2B7:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatSingleMethod, 2, true, true, false, false);
                return true;
            case 0x2D7:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatDoubleMethod, 2, false, true, false, false);
                return true;
            case 0x2F7:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatDoubleMethod, 2, true, true, false, false);
                return true;
            case 0x3D7:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreFloatIntegerIndexedMethod, 0, false, false, false, false);
                return true;
            case 0x255:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadStringImmediateMethod, 0, false, false, false, false);
                return true;
            case 0x215:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true), JitLoadStringIndexedMethod, 0, false, false, false, false);
                return true;
            case 0x2D5:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreStringImmediateMethod, 0, false, false, false, false);
                return true;
            case 0x295:
                spec = Handler(JitSpecFor(raw, JitKind.Handler, memory: true, store: true), JitStoreStringIndexedMethod, 0, false, false, false, false);
                return true;
            default:
                return false;
        }
    }

    private static bool TryClassifyJitGroup3F(uint raw, ref JitSpec spec)
    {
        uint xo = (raw >> 1) & 0x3FF;
        bool rc = (raw & 1) != 0;
        if ((xo & 0x10) != 0)
        {
            uint low = xo & 0x1F;
            switch (low)
            {
                case 0x12:
                case 0x14:
                case 0x15:
                case 0x19:
                case 0x1A:
                case 0x1C:
                case 0x1D:
                case 0x1E:
                case 0x1F:
                    spec = Handler(spec, JitGroup3FMethod, 0, false, false, rc, false);
                    return true;
                case 0x17:
                    spec = Handler(spec, JitGroup3FMethod, 0, false, false, false, false);
                    return true;
                default:
                    return false;
            }
        }

        switch (xo)
        {
            case 0x000:
            case 0x020:
            case 0x040:
                spec = Handler(spec, JitGroup3FMethod, 0, false, false, true, false);
                return true;
            case 0x00C:
                spec = Handler(spec, JitGroup3FMethod, 0, false, false, rc, false);
                return true;
            case 0x00E:
            case 0x00F:
            case 0x028:
            case 0x048:
            case 0x088:
            case 0x108:
            case 0x046:
            case 0x026:
            case 0x247:
            case 0x2C7:
            case 0x086:
                spec = Handler(spec, JitGroup3FMethod, 0, false, false, false, false);
                return true;
            default:
                return false;
        }
    }

    private static JitSpec JitSpecFor(uint raw, JitKind kind, bool memory = false, bool store = false)
    {
        _ = memory;
        _ = store;
        return new JitSpec
        {
            Raw = raw,
            Kind = kind,
        };
    }

    private static JitSpec Handler(JitSpec spec, MethodInfo method, byte callSignature, bool aux1, bool aux2, bool writesCr, bool isStore)
    {
        _ = writesCr;
        _ = isStore;
        spec.Kind = JitKind.Handler;
        spec.Method = method;
        spec.CallSignature = callSignature;
        spec.Aux1 = aux1;
        spec.Aux2 = aux2;
        return spec;
    }

    private static JitSpec MemorySpec(
        JitSpec spec,
        MethodInfo method,
        byte callSignature,
        bool aux1,
        bool aux2,
        byte size,
        bool signed,
        bool store,
        bool update,
        bool indexed)
    {
        spec = Handler(spec, method, callSignature, aux1, aux2, false, store);
        spec.Kind = JitKind.Memory;
        spec.MemorySize = size;
        spec.MemorySigned = signed;
        spec.MemoryStore = store;
        spec.MemoryUpdate = update;
        spec.MemoryIndexed = indexed;
        return spec;
    }

    private JitMemoryInlineKind GetMemoryInlineKind()
    {
        if (_fastRam is null)
        {
            return JitMemoryInlineKind.None;
        }

        if (CanInlineRamMemory())
        {
            return JitMemoryInlineKind.Identity;
        }

        if (IsProtectionOnlyMode() && _poDtlbCache is not null)
        {
            return JitMemoryInlineKind.ProtectionOnly;
        }

        return JitMemoryInlineKind.None;
    }

    private void OnBusAccessObserverChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        RefreshMemoryInlineKind();
    }

    private void RefreshMemoryInlineKind()
    {
        if (IsProtectionOnlyMode() && _fastRam is not null && _poItlbCache is null)
        {
            _poItlbCache = new uint[VtlbEntryCount];
            _poDtlbCache = new uint[VtlbEntryCount];
        }

        JitMemoryInlineKind kind = GetMemoryInlineKind();
        if (!_memoryInlineKindValid || kind != _memoryInlineKind)
        {
            _memoryInlineKind = kind;
            _memoryInlineKindValid = true;
            _memoryInlineKindGeneration++;
        }
    }

    private bool CanInlineRamMemory()
    {
        if (_fastRam is null)
        {
            return false;
        }

        if (_bus is M2Bus fastBus && fastBus.HasAccessObserver)
        {
            return false;
        }

        if ((_msr & MsrDr) == 0)
        {
            return true;
        }

        if (IsProtectionOnlyMode())
        {
            return (_sr[0] & KeyMaskForAccess(IsUserTranslationAccess())) == 0;
        }

        uint size = (uint)_fastRam.Size;
        int transpriv = IsUserTranslationAccess() ? 0 : 1;
        for (int bat = 0; bat < 4; bat++)
        {
            uint upper = _spr[SprDbat0U + (uint)(2 * bat)];
            if (((upper >> transpriv) & 1) == 0)
            {
                continue;
            }

            uint mask = (~upper << 15) & 0xFFFE_0000u;
            if ((0x4000_0000u & mask) != (upper & mask))
            {
                continue;
            }

            uint lower = _spr[SprDbat0U + (uint)(2 * bat + 1)];
            if ((lower & 3) != 2 || (lower & mask) != (upper & mask))
            {
                continue;
            }

            if (((0x4000_0000u + size - 1) & mask) != (upper & mask))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private bool JitPreFlushSlowSpr(uint pc, int cycles)
    {
        return PreFlushSlowSpr(pc, cycles);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool JitAfterMemory(uint nextPc)
    {
        PollSchedulerAbort();
        bool exited = FlushTiming(allowExit: true, nextPc);
        if (_softResetPending)
        {
            ApplyDeferredSoftReset();
            return true;
        }

        return exited || _pc != nextPc;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void JitAfterBranch(uint pc, bool unconditional, bool endsSequence)
    {
        PollSchedulerAbort();
        if (unconditional || _lastBranchTaken)
        {
            FlushTiming(allowExit: true, _pc);
        }
        else if (endsSequence)
        {
            FlushTiming(allowExit: true, unchecked(pc + 4));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool JitAfterSequence(uint nextPc)
    {
        PollSchedulerAbort();
        return FlushTiming(allowExit: true, nextPc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool JitAfterMtmsr(uint nextPc)
    {
        PollSchedulerAbort();
        _checkInts = true;
        return FlushTiming(allowExit: true, nextPc);
    }

    private void JitExecuteSc(uint pc)
    {
        PollSchedulerAbort();
        _pendingCycles = 0;
        _checkInts = false;
        _spr[SprSrr0] = unchecked(pc + 4);
        _spr[SprSrr1] = _msr & MsrMask;
        SetMsr(_msr & ~(MsrIr | MsrDr | MsrPr | MsrEe | MsrPow | MsrTgpr));
        _pc = ExceptionVectorBase() | ExceptionVector(ExceptionSyscall);
    }

    private void JitExecuteRfi(uint pc)
    {
        _ = pc;
        uint nextMsr = (_msr & ~MsrMask) | (_spr[SprSrr1] & MsrMask);
        nextMsr &= ~MsrTgpr;
        SetMsr(nextMsr);
        _pc = _spr[SprSrr0] & ~3u;
    }

    private void JitAfterRfi()
    {
        PollSchedulerAbort();
        _checkInts = true;
        FlushTiming(allowExit: true, _pc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool JitCanContinueSelfLoop(uint expectedPc)
    {
        return !_sliceExited
            && !_externalControlTransfer
            && !_softResetPending
            && _pc == expectedPc
            && _codeWriteGeneration == _selfLoopExpectedGeneration;
    }

    private JitBlockDelegate? CompileJitBlock(DecodedBlock block)
    {
        uint startPc = block.StartPc;
        DecodedInstruction[] instructions = block.Instructions;
        int count = block.JitLimit;
        if (count <= 0 || count != instructions.Length)
        {
            return null;
        }

        try
        {
            DecodedInstruction lastInstruction = instructions[count - 1];
            bool selfLoop = ReferenceEquals(block.BranchTargetBlock, block)
                && lastInstruction.TimingOp is PpcTimingOp.Branch or PpcTimingOp.BranchConditional;
            var method = new DynamicMethod(
                FormattableString.Invariant($"Ppc602Jit_{startPc:X8}"),
                typeof(int),
                [typeof(PowerPc602)],
                typeof(PowerPc602),
                skipVisibility: true);
            RefreshMemoryInlineKind();
            JitMemoryInlineKind inlineKind = _memoryInlineKind;
            if (PerformanceCounters is { } counters)
            {
                if (inlineKind == JitMemoryInlineKind.Identity)
                {
                    counters.JitInlineIdentityBlocks++;
                }
                else if (inlineKind == JitMemoryInlineKind.ProtectionOnly)
                {
                    counters.JitInlinePoBlocks++;
                }
            }

            ILGenerator il = method.GetILGenerator();
            LocalBuilder valueLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder operandLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder condLocal = il.DeclareLocal(typeof(int));
            LocalBuilder? ramBytesLocal = null;
            LocalBuilder? offsetLocal = null;
            if (inlineKind != JitMemoryInlineKind.None)
            {
                ramBytesLocal = il.DeclareLocal(typeof(byte[]));
                offsetLocal = il.DeclareLocal(typeof(uint));
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, JitFastRamField);
                il.Emit(OpCodes.Ldfld, JitRamDataField);
                il.Emit(OpCodes.Stloc, ramBytesLocal);
            }

            Label returnLabel = il.DefineLabel();
            Label earlyReturnLabel = il.DefineLabel();
            Label loopStartLabel = il.DefineLabel();
            if (selfLoop)
            {
                il.MarkLabel(loopStartLabel);
            }

            int accumulatedCycles = 0;
            for (int i = 0; i < count; i++)
            {
                DecodedInstruction instruction = instructions[i];
                if (!TryClassifyJit(instruction.Raw, out JitSpec spec))
                {
                    return null;
                }

                bool slowSpr = instruction.TimingOp is PpcTimingOp.SlowSprRead or PpcTimingOp.SlowSprWrite;
                bool pureInline = spec.Kind is JitKind.Addi or JitKind.Addis or JitKind.Mulli
                    or JitKind.Add or JitKind.Mullw or JitKind.RotateLeftImmediate
                    or JitKind.Ori or JitKind.Oris or JitKind.Xori or JitKind.Xoris
                    or JitKind.AndiDot or JitKind.AndisDot or JitKind.CompareImm
                    or JitKind.CompareReg or JitKind.Mfcr or JitKind.BinaryLogic
                    or JitKind.Ext or JitKind.CrLogical or JitKind.Mfmsr or JitKind.NoOp;
                bool needsPc = !pureInline
                    || slowSpr
                    || instruction.EndsSequence
                    || instruction.BlockEnd
                    || instruction.EndsBlock;
                if (needsPc)
                {
                    EmitWritePc(il, unchecked(instruction.Pc + 4));
                }

                bool mayThrow = spec.Kind is JitKind.Memory or JitKind.Handler;
                if ((mayThrow || slowSpr) && accumulatedCycles != 0)
                {
                    EmitAddPending(il, accumulatedCycles);
                    accumulatedCycles = 0;
                }

                int completedInstructions = i + 1;
                if (slowSpr)
                {
                    EmitPreFlushSlowSpr(il, instruction.Pc, instruction.Cycles, earlyReturnLabel, i);
                }

                if (!EmitJitInstruction(
                        il,
                        spec,
                        instruction.Pc,
                        valueLocal,
                        operandLocal,
                        condLocal,
                        inlineKind,
                        _fastRam?.Size ?? 0,
                        ramBytesLocal,
                        offsetLocal))
                {
                    return null;
                }

                if (slowSpr)
                {
                    if (instruction.TimingOp == PpcTimingOp.SlowSprWrite)
                    {
                        EmitCallBoolHelper(
                            il,
                            JitAfterMtmsrMethod,
                            unchecked((int)(instruction.Pc + 4)),
                            earlyReturnLabel,
                            completedInstructions);
                    }
                }
                else
                {
                    switch (instruction.TimingOp)
                    {
                        case PpcTimingOp.Memory:
                            EmitAddPending(il, instruction.Cycles);
                            EmitCallBoolHelper(
                                il,
                                JitAfterMemoryMethod,
                                unchecked((int)(instruction.Pc + 4)),
                                earlyReturnLabel,
                                completedInstructions);
                            break;
                        case PpcTimingOp.BranchConditional:
                        case PpcTimingOp.Branch:
                        case PpcTimingOp.RegisterBranch:
                            accumulatedCycles += instruction.Cycles;
                            EmitAddPending(il, accumulatedCycles);
                            accumulatedCycles = 0;
                            EmitAddInstructions(il, completedInstructions);
                            EmitAfterBranch(il, instruction);
                            if (selfLoop)
                            {
                                il.Emit(OpCodes.Ldarg_0);
                                il.Emit(OpCodes.Ldc_I4, unchecked((int)block.StartPc));
                                il.Emit(OpCodes.Call, JitCanContinueSelfLoopMethod);
                                il.Emit(OpCodes.Brtrue, loopStartLabel);
                                il.Emit(OpCodes.Br, instruction.UnconditionalBranch ? earlyReturnLabel : returnLabel);
                            }
                            else
                            {
                                il.Emit(OpCodes.Br, returnLabel);
                            }

                            break;
                        case PpcTimingOp.Mtmsr:
                            accumulatedCycles += instruction.Cycles;
                            EmitAddPending(il, accumulatedCycles);
                            accumulatedCycles = 0;
                            EmitCallBoolHelper(
                                il,
                                JitAfterMtmsrMethod,
                                unchecked((int)(instruction.Pc + 4)),
                                earlyReturnLabel,
                                completedInstructions);
                            EmitAddInstructions(il, completedInstructions);
                            il.Emit(OpCodes.Br, returnLabel);
                            break;
                        case PpcTimingOp.Sc:
                            accumulatedCycles = 0;
                            EmitAddInstructions(il, completedInstructions);
                            il.Emit(OpCodes.Br, returnLabel);
                            break;
                        case PpcTimingOp.Rfi:
                            accumulatedCycles += instruction.Cycles;
                            EmitAddPending(il, accumulatedCycles);
                            accumulatedCycles = 0;
                            EmitAddInstructions(il, completedInstructions);
                            il.Emit(OpCodes.Ldarg_0);
                            il.Emit(OpCodes.Call, JitAfterRfiMethod);
                            il.Emit(OpCodes.Br, returnLabel);
                            break;
                        default:
                            if (instruction.EndsSequence)
                            {
                                accumulatedCycles += instruction.Cycles;
                                EmitAddPending(il, accumulatedCycles);
                                accumulatedCycles = 0;
                                EmitCallBoolHelper(
                                    il,
                                    JitAfterSequenceMethod,
                                    unchecked((int)(instruction.Pc + 4)),
                                    earlyReturnLabel,
                                    completedInstructions);
                                EmitAddInstructions(il, completedInstructions);
                                il.Emit(OpCodes.Br, returnLabel);
                            }
                            else
                            {
                                accumulatedCycles += instruction.Cycles;
                            }

                            break;
                    }
                }

                if (instruction.BlockEnd || instruction.EndsBlock || slowSpr && instruction.EndsSequence)
                {
                    if (accumulatedCycles != 0)
                    {
                        EmitAddPending(il, accumulatedCycles);
                        accumulatedCycles = 0;
                    }

                    EmitAddInstructions(il, completedInstructions);
                    il.Emit(OpCodes.Br, returnLabel);
                }
            }

            if (accumulatedCycles != 0)
            {
                EmitAddPending(il, accumulatedCycles);
            }

            EmitAddInstructions(il, count);
            EmitWritePc(il, unchecked(instructions[count - 1].Pc + 4));
            il.Emit(OpCodes.Br, returnLabel);
            il.MarkLabel(earlyReturnLabel);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Ret);
            il.MarkLabel(returnLabel);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Ret);
            JitBlockDelegate result = method.CreateDelegate<JitBlockDelegate>();
            block.JitSelfLoop = selfLoop;
            block.JitInlineKind = inlineKind;
            block.JitInlineGeneration = _memoryInlineKindGeneration;
            return result;
        }
        catch (Exception exception) when (exception is InvalidProgramException
                                              or MethodAccessException
                                              or BadImageFormatException
                                              or TypeLoadException
                                              or NotSupportedException
                                              or ArgumentException)
        {
            return null;
        }
    }

    private static void EmitWritePc(ILGenerator il, uint pc)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
        il.Emit(OpCodes.Stfld, JitPcField);
    }

    private static void EmitAddInstructions(ILGenerator il, int count)
    {
        if (count <= 0)
        {
            return;
        }

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitInstructionsExecutedField);
        il.Emit(OpCodes.Ldc_I4, count);
        il.Emit(OpCodes.Conv_I8);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stfld, JitInstructionsExecutedField);
    }

    private static void EmitAddPending(ILGenerator il, int cycles)
    {
        if (cycles == 0)
        {
            return;
        }

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitPendingCyclesField);
        il.Emit(OpCodes.Ldc_I4, cycles);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stfld, JitPendingCyclesField);
    }

    private static void EmitPreFlushSlowSpr(
        ILGenerator il,
        uint pc,
        int cycles,
        Label earlyReturnLabel,
        int completedInstructions)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
        il.Emit(OpCodes.Ldc_I4, cycles);
        il.Emit(OpCodes.Call, JitPreFlushSlowSprMethod);
        Label continueLabel = il.DefineLabel();
        il.Emit(OpCodes.Brfalse, continueLabel);
        EmitAddInstructions(il, completedInstructions);
        il.Emit(OpCodes.Br, earlyReturnLabel);
        il.MarkLabel(continueLabel);
    }

    private static void EmitCallBoolHelper(
        ILGenerator il,
        MethodInfo method,
        int arg,
        Label earlyReturnLabel,
        int completedInstructions)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, arg);
        il.Emit(OpCodes.Call, method);
        Label continueLabel = il.DefineLabel();
        il.Emit(OpCodes.Brfalse, continueLabel);
        EmitAddInstructions(il, completedInstructions);
        il.Emit(OpCodes.Br, earlyReturnLabel);
        il.MarkLabel(continueLabel);
    }

    private static void EmitAfterBranch(ILGenerator il, DecodedInstruction instruction)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)instruction.Pc));
        il.Emit(OpCodes.Ldc_I4, instruction.UnconditionalBranch ? 1 : 0);
        il.Emit(OpCodes.Ldc_I4, instruction.EndsSequence ? 1 : 0);
        il.Emit(OpCodes.Call, JitAfterBranchMethod);
    }

    private static bool EmitJitInstruction(
        ILGenerator il,
        JitSpec spec,
        uint pc,
        LocalBuilder valueLocal,
        LocalBuilder operandLocal,
        LocalBuilder condLocal,
        JitMemoryInlineKind inlineKind,
        int ramFastSize,
        LocalBuilder? ramBytesLocal,
        LocalBuilder? offsetLocal)
    {
        uint raw = spec.Raw;
        switch (spec.Kind)
        {
            case JitKind.Addi:
                EmitLoadGprRa(il, Ra(raw));
                EmitUInt32Constant(il, unchecked((uint)SignExtend16(raw)));
                il.Emit(OpCodes.Add);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                return true;
            case JitKind.Addis:
                EmitLoadGprRa(il, Ra(raw));
                EmitUInt32Constant(il, unchecked((uint)SignExtend16(raw)) << 16);
                il.Emit(OpCodes.Add);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                return true;
            case JitKind.Mulli:
                EmitLoadGpr(il, Ra(raw));
                il.Emit(OpCodes.Ldc_I4, SignExtend16(raw));
                il.Emit(OpCodes.Mul);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                return true;
            case JitKind.Add:
                EmitLoadGpr(il, Ra(raw));
                EmitLoadGpr(il, Rb(raw));
                il.Emit(OpCodes.Add);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                if (spec.Aux1)
                {
                    EmitSetCr0FromResult(il, valueLocal);
                }

                return true;
            case JitKind.Mullw:
                EmitLoadGpr(il, Ra(raw));
                EmitLoadGpr(il, Rb(raw));
                il.Emit(OpCodes.Mul);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                if (spec.Aux1)
                {
                    EmitSetCr0FromResult(il, valueLocal);
                }

                return true;
            case JitKind.RotateLeftImmediate:
                {
                    int shift = (int)((raw >> 11) & 0x1F);
                    uint mb = (raw >> 6) & 0x1F;
                    uint me = (raw >> 1) & 0x1F;
                    uint mask = RlwMask(mb, me);
                    EmitLoadGpr(il, Rs(raw));
                    if (shift != 0)
                    {
                        il.Emit(OpCodes.Stloc, valueLocal);
                        il.Emit(OpCodes.Ldloc, valueLocal);
                        il.Emit(OpCodes.Ldc_I4, shift);
                        il.Emit(OpCodes.Shl);
                        il.Emit(OpCodes.Ldloc, valueLocal);
                        il.Emit(OpCodes.Ldc_I4, 32 - shift);
                        il.Emit(OpCodes.Shr_Un);
                        il.Emit(OpCodes.Or);
                    }

                    EmitUInt32Constant(il, mask);
                    il.Emit(OpCodes.And);
                    il.Emit(OpCodes.Stloc, valueLocal);
                    EmitStoreGpr(il, Ra(raw), valueLocal);
                    if ((raw & 1) != 0)
                    {
                        EmitSetCr0FromResult(il, valueLocal);
                    }

                    return true;
                }
            case JitKind.Ori:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw));
                il.Emit(OpCodes.Or);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                return true;
            case JitKind.Oris:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw) << 16);
                il.Emit(OpCodes.Or);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                return true;
            case JitKind.Xori:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw));
                il.Emit(OpCodes.Xor);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                return true;
            case JitKind.Xoris:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw) << 16);
                il.Emit(OpCodes.Xor);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                return true;
            case JitKind.AndiDot:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw));
                il.Emit(OpCodes.And);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                EmitSetCr0FromResult(il, valueLocal);
                return true;
            case JitKind.AndisDot:
                EmitLoadGpr(il, Rs(raw));
                EmitUInt32Constant(il, Uimm(raw) << 16);
                il.Emit(OpCodes.And);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                EmitSetCr0FromResult(il, valueLocal);
                return true;
            case JitKind.CompareImm:
                EmitLoadGpr(il, Ra(raw));
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitUInt32Constant(il, spec.Aux1 ? unchecked((uint)SignExtend16(raw)) : Uimm(raw));
                il.Emit(OpCodes.Stloc, operandLocal);
                EmitSetCrFieldCompare(il, Crfd(raw), spec.Aux1, valueLocal, operandLocal);
                return true;
            case JitKind.CompareReg:
                EmitLoadGpr(il, Ra(raw));
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitLoadGpr(il, Rb(raw));
                il.Emit(OpCodes.Stloc, operandLocal);
                EmitSetCrFieldCompare(il, Crfd(raw), spec.Aux1, valueLocal, operandLocal);
                return true;
            case JitKind.Mfcr:
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, JitCrField);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                return true;
            case JitKind.BinaryLogic:
                EmitLoadGpr(il, Rs(raw));
                EmitLoadGpr(il, Rb(raw));
                switch (spec.Operation)
                {
                    case 0:
                        il.Emit(OpCodes.And);
                        break;
                    case 1:
                        il.Emit(OpCodes.Not);
                        il.Emit(OpCodes.And);
                        break;
                    case 2:
                        il.Emit(OpCodes.Or);
                        break;
                    case 3:
                        il.Emit(OpCodes.Not);
                        il.Emit(OpCodes.Or);
                        break;
                    case 4:
                        il.Emit(OpCodes.Xor);
                        break;
                    case 5:
                        il.Emit(OpCodes.And);
                        il.Emit(OpCodes.Not);
                        break;
                    case 6:
                        il.Emit(OpCodes.Or);
                        il.Emit(OpCodes.Not);
                        break;
                    default:
                        il.Emit(OpCodes.Xor);
                        il.Emit(OpCodes.Not);
                        break;
                }

                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                if (spec.Aux1)
                {
                    EmitSetCr0FromResult(il, valueLocal);
                }

                return true;
            case JitKind.Ext:
                EmitLoadGpr(il, Rs(raw));
                switch (spec.Operation)
                {
                    case 0:
                        il.Emit(OpCodes.Call, JitCountLeadingZerosMethod);
                        break;
                    case 1:
                        il.Emit(OpCodes.Conv_I1);
                        il.Emit(OpCodes.Conv_U4);
                        break;
                    default:
                        il.Emit(OpCodes.Conv_I2);
                        il.Emit(OpCodes.Conv_U4);
                        break;
                }

                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Ra(raw), valueLocal);
                if (spec.Aux1)
                {
                    EmitSetCr0FromResult(il, valueLocal);
                }

                return true;
            case JitKind.BranchConditional:
                {
                    uint bo = (raw >> 21) & 0x1F;
                    uint bi = (raw >> 16) & 0x1F;
                    bool link = (raw & 1) != 0;
                    il.Emit(OpCodes.Ldc_I4_1);
                    il.Emit(OpCodes.Stloc, condLocal);
                    if ((bo & 0x04) == 0)
                    {
                        EmitLoadSpr(il, SprCtr);
                        il.Emit(OpCodes.Ldc_I4_1);
                        il.Emit(OpCodes.Sub);
                        il.Emit(OpCodes.Stloc, valueLocal);
                        EmitStoreSpr(il, SprCtr, valueLocal);
                        il.Emit(OpCodes.Ldloc, condLocal);
                        il.Emit(OpCodes.Ldloc, valueLocal);
                        if ((bo & 0x02) != 0)
                        {
                            il.Emit(OpCodes.Ldc_I4_0);
                            il.Emit(OpCodes.Ceq);
                        }
                        else
                        {
                            il.Emit(OpCodes.Ldc_I4_0);
                            il.Emit(OpCodes.Cgt_Un);
                        }

                        il.Emit(OpCodes.And);
                        il.Emit(OpCodes.Stloc, condLocal);
                    }

                    if ((bo & 0x10) == 0)
                    {
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Ldfld, JitCrField);
                        EmitUInt32Constant(il, 0x8000_0000u >> (int)bi);
                        il.Emit(OpCodes.And);
                        il.Emit(OpCodes.Ldc_I4_0);
                        il.Emit((bo & 0x08) != 0 ? OpCodes.Cgt_Un : OpCodes.Ceq);
                        il.Emit(OpCodes.Stloc, operandLocal);
                        il.Emit(OpCodes.Ldloc, condLocal);
                        il.Emit(OpCodes.Ldloc, operandLocal);
                        il.Emit(OpCodes.And);
                        il.Emit(OpCodes.Stloc, condLocal);
                    }

                    if (link)
                    {
                        il.Emit(OpCodes.Ldc_I4, unchecked((int)(pc + 4)));
                        il.Emit(OpCodes.Stloc, valueLocal);
                        EmitStoreSpr(il, SprLr, valueLocal);
                    }

                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldloc, condLocal);
                    il.Emit(OpCodes.Ldc_I4_0);
                    il.Emit(OpCodes.Cgt_Un);
                    il.Emit(OpCodes.Stfld, JitLastBranchTakenField);
                    Label notTakenLabel = il.DefineLabel();
                    il.Emit(OpCodes.Ldloc, condLocal);
                    il.Emit(OpCodes.Brfalse, notTakenLabel);
                    EmitWritePc(il, BranchTargetPc(raw, pc));
                    il.MarkLabel(notTakenLabel);
                    return true;
                }
            case JitKind.Branch:
                {
                    if ((raw & 1) != 0)
                    {
                        il.Emit(OpCodes.Ldc_I4, unchecked((int)(pc + 4)));
                        il.Emit(OpCodes.Stloc, valueLocal);
                        EmitStoreSpr(il, SprLr, valueLocal);
                    }

                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldc_I4_1);
                    il.Emit(OpCodes.Stfld, JitLastBranchTakenField);
                    EmitWritePc(il, BranchTargetPc(raw, pc));
                    return true;
                }
            case JitKind.RegisterBranch:
                {
                    bool toLr = ((raw >> 1) & 0x3FF) == 0x010;
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                    il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                    il.Emit(OpCodes.Ldc_I4, toLr ? 1 : 0);
                    il.Emit(OpCodes.Ldc_I4, toLr ? 0 : 1);
                    il.Emit(OpCodes.Call, JitBranchConditionalMethod);
                    return true;
                }

            case JitKind.CrLogical:
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Call, JitGroup13Method);
                return true;
            case JitKind.Sc:
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Call, JitExecuteScMethod);
                return true;
            case JitKind.Rfi:
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Call, JitExecuteRfiMethod);
                return true;
            case JitKind.Mtmsr:
                il.Emit(OpCodes.Ldarg_0);
                EmitLoadGpr(il, Rs(raw));
                il.Emit(OpCodes.Call, JitSetMsrMethod);
                return true;
            case JitKind.Mfmsr:
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, JitMsrField);
                il.Emit(OpCodes.Stloc, valueLocal);
                EmitStoreGpr(il, Rd(raw), valueLocal);
                return true;
            case JitKind.NoOp:
                return true;
            case JitKind.Memory:
                return EmitJitMemory(
                    il,
                    spec,
                    raw,
                    inlineKind,
                    ramFastSize,
                    operandLocal,
                    valueLocal,
                    ramBytesLocal,
                    offsetLocal);
            case JitKind.Handler:
                if (spec.Method is null)
                {
                    return false;
                }

                EmitHandlerCall(il, spec, raw);
                return true;
            default:
                return false;
        }
    }

    private static void EmitHandlerCall(ILGenerator il, JitSpec spec, uint raw)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
        if (spec.CallSignature >= 1)
        {
            il.Emit(OpCodes.Ldc_I4, spec.Aux1 ? 1 : 0);
        }

        if (spec.CallSignature >= 2)
        {
            il.Emit(OpCodes.Ldc_I4, spec.Aux2 ? 1 : 0);
        }

        il.Emit(OpCodes.Call, spec.Method!);
    }

    private static bool EmitJitMemory(
        ILGenerator il,
        JitSpec spec,
        uint raw,
        JitMemoryInlineKind inlineKind,
        int ramFastSize,
        LocalBuilder operandLocal,
        LocalBuilder valueLocal,
        LocalBuilder? ramBytesLocal,
        LocalBuilder? offsetLocal)
    {
        if (spec.Method is null)
        {
            return false;
        }

        if (inlineKind == JitMemoryInlineKind.None
            || ramBytesLocal is null
            || offsetLocal is null
            || ramFastSize <= 0
            || spec.MemorySize is not (1 or 2 or 4))
        {
            EmitHandlerCall(il, spec, raw);
            return true;
        }

        if (spec.MemoryIndexed)
        {
            EmitLoadMemoryBase(il, Ra(raw), spec.MemoryUpdate);
            EmitLoadGpr(il, Rb(raw));
            il.Emit(OpCodes.Add);
        }
        else
        {
            EmitLoadMemoryBase(il, Ra(raw), spec.MemoryUpdate);
            EmitUInt32Constant(il, unchecked((uint)SignExtend16(raw)));
            il.Emit(OpCodes.Add);
        }

        il.Emit(OpCodes.Stloc, operandLocal);
        Label slowLabel = il.DefineLabel();
        Label doneLabel = il.DefineLabel();
        if (inlineKind == JitMemoryInlineKind.ProtectionOnly)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldloc, operandLocal);
            il.Emit(OpCodes.Ldc_I4, spec.MemoryStore ? 1 : 0);
            il.Emit(OpCodes.Call, JitValidatePoDataAccessMethod);
            il.Emit(OpCodes.Brfalse, slowLabel);
        }

        il.Emit(OpCodes.Ldloc, operandLocal);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)M2Constants.MainRamBaseAddress));
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Stloc, offsetLocal);
        if (spec.MemorySize > 1)
        {
            il.Emit(OpCodes.Ldloc, operandLocal);
            il.Emit(OpCodes.Ldc_I4, spec.MemorySize - 1);
            il.Emit(OpCodes.And);
            il.Emit(OpCodes.Brtrue, slowLabel);
        }

        il.Emit(OpCodes.Ldloc, offsetLocal);
        il.Emit(OpCodes.Ldc_I4, ramFastSize - spec.MemorySize);
        il.Emit(OpCodes.Bgt_Un, slowLabel);
        if (spec.MemoryStore)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, JitRamCodePageFlagsField);
            il.Emit(OpCodes.Ldloc, offsetLocal);
            il.Emit(OpCodes.Ldc_I4, 12);
            il.Emit(OpCodes.Shr_Un);
            il.Emit(OpCodes.Ldelem_U1);
            il.Emit(OpCodes.Brtrue, slowLabel);
        }

        if (!spec.MemoryStore)
        {
            if (spec.MemorySize == 1)
            {
                il.Emit(OpCodes.Ldloc, ramBytesLocal);
                il.Emit(OpCodes.Ldloc, offsetLocal);
                il.Emit(OpCodes.Ldelem_U1);
            }
            else if (spec.MemorySize == 2)
            {
                EmitReadWordBytes(il, ramBytesLocal, offsetLocal, 2);
                if (spec.MemorySigned)
                {
                    il.Emit(OpCodes.Conv_I2);
                    il.Emit(OpCodes.Conv_U4);
                }
            }
            else
            {
                EmitReadWordBytes(il, ramBytesLocal, offsetLocal, 4);
            }

            il.Emit(OpCodes.Stloc, valueLocal);
            if (spec.MemoryUpdate)
            {
                EmitStoreGpr(il, Ra(raw), operandLocal);
            }

            EmitStoreGpr(il, Rd(raw), valueLocal);
        }
        else
        {
            EmitLoadGpr(il, Rs(raw));
            il.Emit(OpCodes.Stloc, valueLocal);
            if (spec.MemorySize == 1)
            {
                il.Emit(OpCodes.Ldloc, ramBytesLocal);
                il.Emit(OpCodes.Ldloc, offsetLocal);
                il.Emit(OpCodes.Ldloc, valueLocal);
                il.Emit(OpCodes.Conv_U1);
                il.Emit(OpCodes.Stelem_I1);
            }
            else
            {
                EmitWriteWordBytes(il, ramBytesLocal, offsetLocal, valueLocal, spec.MemorySize);
            }

            if (spec.MemoryUpdate)
            {
                EmitStoreGpr(il, Ra(raw), operandLocal);
            }
        }

        il.Emit(OpCodes.Br, doneLabel);
        il.MarkLabel(slowLabel);
        EmitHandlerCall(il, spec, raw);
        il.MarkLabel(doneLabel);
        return true;
    }

    private static void EmitLoadSpr(ILGenerator il, uint spr)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitSprField);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)spr));
        il.Emit(OpCodes.Ldelem_U4);
    }

    private static void EmitStoreSpr(ILGenerator il, uint spr, LocalBuilder valueLocal)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitSprField);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)spr));
        il.Emit(OpCodes.Ldloc, valueLocal);
        il.Emit(OpCodes.Stelem_I4);
    }

    private static void EmitLoadMemoryBase(ILGenerator il, int ra, bool update)
    {
        if (update)
        {
            EmitLoadGpr(il, ra);
        }
        else
        {
            EmitLoadGprRa(il, ra);
        }
    }

    private static void EmitReadWordBytes(ILGenerator il, LocalBuilder ramBytesLocal, LocalBuilder offsetLocal, int size)
    {
        for (int i = 0; i < size; i++)
        {
            il.Emit(OpCodes.Ldloc, ramBytesLocal);
            il.Emit(OpCodes.Ldloc, offsetLocal);
            if (i > 0)
            {
                il.Emit(OpCodes.Ldc_I4, i);
                il.Emit(OpCodes.Add);
            }

            il.Emit(OpCodes.Ldelem_U1);
            il.Emit(OpCodes.Ldc_I4, (size - 1 - i) * 8);
            il.Emit(OpCodes.Shl);
            if (i > 0)
            {
                il.Emit(OpCodes.Or);
            }
        }
    }

    private static void EmitWriteWordBytes(ILGenerator il, LocalBuilder ramBytesLocal, LocalBuilder offsetLocal, LocalBuilder valueLocal, int size)
    {
        for (int i = 0; i < size; i++)
        {
            il.Emit(OpCodes.Ldloc, ramBytesLocal);
            il.Emit(OpCodes.Ldloc, offsetLocal);
            if (i > 0)
            {
                il.Emit(OpCodes.Ldc_I4, i);
                il.Emit(OpCodes.Add);
            }

            il.Emit(OpCodes.Ldloc, valueLocal);
            int shift = (size - 1 - i) * 8;
            if (shift > 0)
            {
                il.Emit(OpCodes.Ldc_I4, shift);
                il.Emit(OpCodes.Shr_Un);
            }

            il.Emit(OpCodes.Conv_U1);
            il.Emit(OpCodes.Stelem_I1);
        }
    }

    private static void EmitSetCrFieldCompare(ILGenerator il, int field, bool signed, LocalBuilder left, LocalBuilder right)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, field);
        il.Emit(OpCodes.Ldc_I4, signed ? 1 : 0);
        il.Emit(OpCodes.Ldloc, left);
        il.Emit(OpCodes.Ldloc, right);
        il.Emit(OpCodes.Call, JitSetCrFieldCompareMethod);
    }

    private static void EmitSetCr0FromResult(ILGenerator il, LocalBuilder result)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldloc, result);
        il.Emit(OpCodes.Call, JitSetCr0FromResultMethod);
    }

    private static void EmitLoadGpr(ILGenerator il, int register)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitGprField);
        il.Emit(OpCodes.Ldc_I4, register);
        il.Emit(OpCodes.Ldelem_U4);
    }

    private static void EmitLoadGprRa(ILGenerator il, int register)
    {
        if (register == 0)
        {
            il.Emit(OpCodes.Ldc_I4_0);
        }
        else
        {
            EmitLoadGpr(il, register);
        }
    }

    private static void EmitStoreGpr(ILGenerator il, int register, LocalBuilder valueLocal)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitGprField);
        il.Emit(OpCodes.Ldc_I4, register);
        il.Emit(OpCodes.Ldloc, valueLocal);
        il.Emit(OpCodes.Stelem_I4);
    }

    private static void EmitUInt32Constant(ILGenerator il, uint value)
    {
        il.Emit(OpCodes.Ldc_I4, unchecked((int)value));
    }
}
