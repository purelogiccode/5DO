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
        Mtmsr,
        Mfmsr,
        NoOp,
        Memory,
        Handler,
    }

    private struct JitSpec
    {
        public JitKind Kind;
        public uint Raw;
        public bool Aux1;
        public bool Aux2;
        public bool WritesCr;
        public bool IsMemory;
        public byte CallSignature;
        public byte Operation;
        public MethodInfo? Method;
        public byte MemorySize;
        public bool MemorySigned;
        public bool MemoryStore;
        public bool MemoryUpdate;
        public bool MemoryIndexed;
    }

    private static readonly FieldInfo JitGprField = GetJitField("_gpr");
    private static readonly FieldInfo JitCodeWriteGenerationField = GetJitField("_codeWriteGeneration");
    private static readonly FieldInfo JitFastRamField = GetJitField("_fastRam");
    private static readonly FieldInfo JitRamCodePageFlagsField = GetJitField("_ramCodePageFlags");
    private static readonly FieldInfo JitRamDataField = typeof(M2Memory).GetField("_data", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(M2Memory).FullName, "_data");
    private static readonly FieldInfo JitCrField = GetJitField("_cr");
    private static readonly FieldInfo JitPcField = GetJitField("_pc");
    private static readonly FieldInfo JitCyclesField = GetJitField("_cycles");
    private static readonly FieldInfo JitInstructionsExecutedField = GetJitField("_instructionsExecuted");
    private static readonly FieldInfo JitUnflushedCyclesField = GetJitField("_unflushedCycles");
    private static readonly FieldInfo JitPreviousModifiedCrField = GetJitField("_previousModifiedCr");
    private static readonly FieldInfo JitPendingCyclesField = GetJitField("_pendingCycles");
    private static readonly FieldInfo JitIrqPendingField = GetJitField("_irqPending");
    private static readonly FieldInfo JitMsrField = GetJitField("_msr");
    private static readonly FieldInfo JitInstructionModifiedCrField = GetJitField("_instructionModifiedCr");
    private static readonly FieldInfo JitTicksBeforeInstructionField = GetJitField("_jitTicksBeforeInstruction");
    private static readonly FieldInfo JitCyclesBeforeInstructionField = GetJitField("_jitCyclesBeforeInstruction");
    private static readonly MethodInfo JitUpdateSignatureMethod = GetJitMethod(nameof(UpdateTranslationSignature));

    private static readonly MethodInfo JitSetCrFieldCompareMethod = GetJitMethod(nameof(SetCrFieldCompare), typeof(int), typeof(bool), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitSetCr0FromResultMethod = GetJitMethod(nameof(SetCr0FromResult), typeof(uint));
    private static readonly MethodInfo JitCountLeadingZerosMethod = GetJitStaticMethod(nameof(CountLeadingZeros), typeof(uint));
    private static readonly MethodInfo JitSubficMethod = GetJitMethod(nameof(ExecuteSubfic), typeof(uint));
    private static readonly MethodInfo JitAddicMethod = GetJitMethod(nameof(ExecuteAddic), typeof(uint), typeof(bool));
    private static readonly MethodInfo JitRlwimiMethod = GetJitMethod(nameof(ExecuteRlwimi), typeof(uint));
    private static readonly MethodInfo JitRlwinmMethod = GetJitMethod(nameof(ExecuteRlwinm), typeof(uint));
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
    private static readonly MethodInfo JitBranchMethod = GetJitMethod(nameof(ExecuteBranch), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitGroup13Method = GetJitMethod(nameof(ExecuteGroup13), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitMfsprMethod = GetJitMethod(nameof(ExecuteMfspr), typeof(uint));
    private static readonly MethodInfo JitMtsprMethod = GetJitMethod(nameof(ExecuteMtspr), typeof(uint));
    private static readonly MethodInfo JitMftbMethod = GetJitMethod(nameof(ExecuteMftb), typeof(uint));
    private static readonly MethodInfo JitFinishConditionalBranchMethod = GetJitMethod(nameof(JitFinishConditionalBranch), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitFinishBranchMethod = GetJitMethod(nameof(JitFinishBranch), typeof(uint));
    private static readonly MethodInfo JitFinishRegisterBranchMethod = GetJitMethod(nameof(JitFinishRegisterBranch), typeof(uint), typeof(uint));
    private static readonly MethodInfo JitFinishCrLogicalMethod = GetJitMethod(nameof(JitFinishCrLogical));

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
                spec.WritesCr = true;
                return true;
            case 0x0B:
                spec.Kind = JitKind.CompareImm;
                spec.Aux1 = true;
                spec.WritesCr = true;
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
                spec = Handler(JitSpecFor(raw, JitKind.Handler), JitRlwinmMethod, 0, false, false, rc, false);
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
                spec.WritesCr = true;
                return true;
            case 0x1D:
                spec.Kind = JitKind.AndisDot;
                spec.WritesCr = true;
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
                {
                    uint spr = unchecked((uint)SprField(raw));
                    if (spr is SprXer or SprLr or SprCtr or SprSprg0 or SprSprg1 or SprSprg2 or SprSprg3 or SprPvr)
                    {
                        spec = Handler(spec, JitMtsprMethod, 0, false, false, false, false);
                        return true;
                    }

                    return false;
                }

            case 0x036:
            case 0x056:
            case 0x0F6:
            case 0x116:
            case 0x256:
            case 0x356:
            case 0x1D6:
            case 0x236:
            case 0x3D6:
            case 0x132:
            case 0x172:
            case 0x3D2:
            case 0x3F2:
                spec.Kind = JitKind.NoOp;
                return true;
            case 0x04B:
                spec = Handler(spec, JitMulhwMethod, 1, rc, false, rc, false);
                return true;
            case 0x00B:
                spec = Handler(spec, JitMulhwuMethod, 1, rc, false, rc, false);
                return true;
            case 0x0EB:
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
                spec.WritesCr = true;
                return true;
            case 0x020:
                spec.Kind = JitKind.CompareReg;
                spec.Aux1 = false;
                spec.WritesCr = true;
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
                spec.WritesCr = rc;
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
                spec.WritesCr = rc;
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
        _ = store;
        return new JitSpec
        {
            Raw = raw,
            Kind = kind,
            IsMemory = memory,
        };
    }

    private static JitSpec Handler(JitSpec spec, MethodInfo method, byte callSignature, bool aux1, bool aux2, bool writesCr, bool isStore)
    {
        _ = isStore;
        spec.Kind = JitKind.Handler;
        spec.Method = method;
        spec.CallSignature = callSignature;
        spec.Aux1 = aux1;
        spec.Aux2 = aux2;
        spec.WritesCr = writesCr;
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
        spec.IsMemory = true;
        spec.MemorySize = size;
        spec.MemorySigned = signed;
        spec.MemoryStore = store;
        spec.MemoryUpdate = update;
        spec.MemoryIndexed = indexed;
        return spec;
    }

    private bool CanInlineRamMemory()
    {
        if (_fastRam is null)
        {
            return false;
        }

        if ((_msr & MsrDr) == 0 || (_spr[SprHid0] & 0x80) != 0)
        {
            return true;
        }

        uint size = (uint)_fastRam.Size;
        int transpriv = (_msr & MsrPr) != 0 ? 0 : 1;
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int JitFinishConditionalBranch(uint raw, uint pc)
    {
        bool taken = _pc != pc + 4;
        int cycles = ((raw >> 21) & 0x10) == 0 && !_previousModifiedCr ? 0 : 1;
        if (cycles == 0)
        {
            int offset = SignExtend14(raw);
            uint target = (raw & 2) != 0 ? unchecked((uint)offset) : unchecked(pc + (uint)offset);
            if (target == pc)
            {
                cycles = 1;
            }
        }

        bool endsBlock = taken || ((raw >> 21) & 0x14) == 0x14;
        if (cycles == 0 && endsBlock && _unflushedCycles == 0)
        {
            cycles = 1;
        }

        if (endsBlock)
        {
            _unflushedCycles = 0;
            _previousModifiedCr = false;
        }
        else
        {
            _unflushedCycles += cycles;
            _previousModifiedCr = _instructionModifiedCr;
        }

        return cycles;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int JitFinishBranch(uint pc)
    {
        int cycles = _pc != pc ? 0 : 1;
        if (cycles == 0 && _unflushedCycles == 0)
        {
            cycles = 1;
        }

        _unflushedCycles = 0;
        _previousModifiedCr = false;
        return cycles;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int JitFinishRegisterBranch(uint raw, uint pc)
    {
        bool taken = _pc != pc + 4;
        if (taken || ((raw >> 21) & 0x14) == 0x14)
        {
            _unflushedCycles = 0;
            _previousModifiedCr = false;
        }
        else
        {
            _unflushedCycles += 1;
            _previousModifiedCr = _instructionModifiedCr;
        }

        return 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int JitFinishCrLogical()
    {
        int cycles = _previousModifiedCr ? 1 : 0;
        _unflushedCycles += cycles;
        _previousModifiedCr = _instructionModifiedCr;
        return cycles;
    }

    private struct JitTimingState
    {
        public bool Pending;
        public bool ResetUnflushed;
        public bool PreviousModifiedCr;
        public int UnflushedAdd;
        public int PendingCycles;

        public void Apply(DecodedInstruction instruction, bool writesCr)
        {
            if (instruction.EndsBlock)
            {
                ResetUnflushed = true;
                UnflushedAdd = 0;
                PreviousModifiedCr = false;
            }
            else if (instruction.Flush)
            {
                ResetUnflushed = true;
                UnflushedAdd = 0;
                PreviousModifiedCr = writesCr;
            }
            else
            {
                UnflushedAdd += instruction.Cycles;
                PreviousModifiedCr = writesCr;
            }

            if (instruction.Cycles > 1)
            {
                PendingCycles = instruction.Cycles - 1;
            }

            Pending = true;
        }

        public void Clear()
        {
            Pending = false;
            ResetUnflushed = false;
            PreviousModifiedCr = false;
            UnflushedAdd = 0;
            PendingCycles = 0;
        }
    }

    private JitBlockDelegate? CompileJitBlock(DecodedBlock block)
    {
        uint startPc = block.StartPc;
        DecodedInstruction[] instructions = block.Instructions;
        int count = block.JitLimit;
        bool inlineRam = CanInlineRamMemory();
        try
        {
            var method = new DynamicMethod(
                FormattableString.Invariant($"Ppc602Jit_{startPc:X8}"),
                typeof(int),
                [typeof(PowerPc602)],
                typeof(PowerPc602),
                skipVisibility: true);
            ILGenerator il = method.GetILGenerator();
            LocalBuilder valueLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder operandLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder ticksLocal = il.DeclareLocal(typeof(int));
            LocalBuilder cyclesLocal = il.DeclareLocal(typeof(int));
            LocalBuilder openLocal = il.DeclareLocal(typeof(int));
            LocalBuilder cyclesResultLocal = il.DeclareLocal(typeof(int));
            LocalBuilder scratchLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder ramBytesLocal = il.DeclareLocal(typeof(byte[]));
            LocalBuilder generationLocal = il.DeclareLocal(typeof(uint));
            LocalBuilder slowLocal = il.DeclareLocal(typeof(int));
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, JitCodeWriteGenerationField);
            il.Emit(OpCodes.Stloc, generationLocal);
            if (inlineRam)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, JitFastRamField);
                il.Emit(OpCodes.Ldfld, JitRamDataField);
                il.Emit(OpCodes.Stloc, ramBytesLocal);
            }

            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Stloc, ticksLocal);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Stloc, cyclesLocal);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Stloc, openLocal);
            var timingState = new JitTimingState();
            bool clearOpenOnNextStatic = false;
            int pendingStaticTicks = 0;
            for (int i = 0; i < count; i++)
            {
                DecodedInstruction instruction = instructions[i];
                if (!TryClassifyJit(instruction.Raw, out JitSpec spec))
                {
                    return null;
                }

                bool dynamic = spec.Kind is JitKind.BranchConditional or JitKind.Branch or JitKind.RegisterBranch or JitKind.CrLogical;
                if (dynamic)
                {
                    EmitFlushTiming(il, ref timingState);
                    if (pendingStaticTicks > 0)
                    {
                        EmitAddLocalCount(il, ticksLocal, pendingStaticTicks);
                        EmitAddLocalCount(il, cyclesLocal, pendingStaticTicks);
                        pendingStaticTicks = 0;
                    }
                    if (spec.Kind is JitKind.BranchConditional or JitKind.RegisterBranch)
                    {
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Ldc_I4, unchecked((int)(instruction.Pc + 4)));
                        il.Emit(OpCodes.Stfld, JitPcField);
                    }
                }
                else
                {
                    if (spec.IsMemory)
                    {
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Ldc_I4, unchecked((int)(instruction.Pc + 4)));
                        il.Emit(OpCodes.Stfld, JitPcField);
                        il.Emit(OpCodes.Ldarg_0);
                        EmitLocalPlus(il, ticksLocal, pendingStaticTicks);
                        il.Emit(OpCodes.Stfld, JitTicksBeforeInstructionField);
                        il.Emit(OpCodes.Ldarg_0);
                        EmitLocalPlus(il, cyclesLocal, pendingStaticTicks);
                        il.Emit(OpCodes.Stfld, JitCyclesBeforeInstructionField);
                    }

                    if (ReferenceEquals(spec.Method, JitMfsprMethod) || ReferenceEquals(spec.Method, JitMftbMethod))
                    {
                        if (pendingStaticTicks > 0)
                        {
                            EmitAddLocalCount(il, ticksLocal, pendingStaticTicks);
                            EmitAddLocalCount(il, cyclesLocal, pendingStaticTicks);
                            pendingStaticTicks = 0;
                        }

                        EmitFlushCycles(il, cyclesLocal);
                    }
                }

                if (!EmitJitInstruction(il, spec, instruction.Pc, inlineRam, !inlineRam || _fastRam is null ? 0 : _fastRam.Size, valueLocal, operandLocal, scratchLocal, ramBytesLocal, slowLocal, ticksLocal, openLocal, cyclesLocal, cyclesResultLocal))
                {
                    return null;
                }

                if (dynamic)
                {
                    if (spec.Kind == JitKind.CrLogical)
                    {
                        clearOpenOnNextStatic = true;
                    }
                }
                else
                {
                    if (clearOpenOnNextStatic)
                    {
                        il.Emit(OpCodes.Ldc_I4_0);
                        il.Emit(OpCodes.Stloc, openLocal);
                        clearOpenOnNextStatic = false;
                    }

                    timingState.Apply(instruction, spec.WritesCr);
                    pendingStaticTicks++;
                    if (spec.IsMemory)
                    {
                        EmitMemorySlowPostCheck(
                            il,
                            i + 1,
                            spec.Kind == JitKind.Memory,
                            slowLocal,
                            generationLocal,
                            ticksLocal,
                            cyclesLocal,
                            openLocal,
                            timingState,
                            pendingStaticTicks);
                    }
                }
            }

            bool lastIsBranch = count > 0
                && instructions[count - 1].Kind is InstructionTimingKind.ConditionalBranch or InstructionTimingKind.Branch or InstructionTimingKind.RegisterBranch;
            if (!lastIsBranch)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)(instructions[count - 1].Pc + 4)));
                il.Emit(OpCodes.Stfld, JitPcField);
            }

            if (pendingStaticTicks > 0)
            {
                EmitAddLocalCount(il, ticksLocal, pendingStaticTicks);
                EmitAddLocalCount(il, cyclesLocal, pendingStaticTicks);
            }

            EmitFlushTiming(il, ref timingState);
            EmitFlushCycles(il, cyclesLocal);
            EmitAddInstructions(il, count);
            EmitReturnPacked(il, ticksLocal, openLocal);
            JitBlockDelegate result = method.CreateDelegate<JitBlockDelegate>();
            block.DataMappingSensitive = inlineRam;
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

    private static void EmitAddLocal(ILGenerator il, LocalBuilder local)
    {
        il.Emit(OpCodes.Ldloc, local);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stloc, local);
    }

    private static void EmitAddLocalCount(ILGenerator il, LocalBuilder local, int count)
    {
        if (count <= 0)
        {
            return;
        }

        il.Emit(OpCodes.Ldloc, local);
        il.Emit(OpCodes.Ldc_I4, count);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stloc, local);
    }

    private static void EmitLocalPlus(ILGenerator il, LocalBuilder local, int add)
    {
        il.Emit(OpCodes.Ldloc, local);
        if (add != 0)
        {
            il.Emit(OpCodes.Ldc_I4, add);
            il.Emit(OpCodes.Add);
        }
    }

    private static void EmitFlushTiming(ILGenerator il, ref JitTimingState state)
    {
        if (!state.Pending)
        {
            return;
        }

        if (state.ResetUnflushed)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, state.UnflushedAdd);
            il.Emit(OpCodes.Stfld, JitUnflushedCyclesField);
        }
        else if (state.UnflushedAdd != 0)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, JitUnflushedCyclesField);
            il.Emit(OpCodes.Ldc_I4, state.UnflushedAdd);
            il.Emit(OpCodes.Add);
            il.Emit(OpCodes.Stfld, JitUnflushedCyclesField);
        }

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, state.PreviousModifiedCr ? 1 : 0);
        il.Emit(OpCodes.Stfld, JitPreviousModifiedCrField);
        if (state.PendingCycles > 0)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, state.PendingCycles);
            il.Emit(OpCodes.Stfld, JitPendingCyclesField);
        }

        state.Clear();
    }

    private static void EmitFlushCycles(ILGenerator il, LocalBuilder cyclesLocal)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitCyclesField);
        il.Emit(OpCodes.Ldloc, cyclesLocal);
        il.Emit(OpCodes.Conv_I8);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stfld, JitCyclesField);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Stloc, cyclesLocal);
    }

    private static void EmitReturnPacked(ILGenerator il, LocalBuilder ticksLocal, LocalBuilder openLocal)
    {
        il.Emit(OpCodes.Ldloc, ticksLocal);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Shl);
        il.Emit(OpCodes.Ldloc, openLocal);
        il.Emit(OpCodes.Or);
        il.Emit(OpCodes.Ret);
    }

    private static bool EmitJitInstruction(ILGenerator il, JitSpec spec, uint pc, bool inlineRam, int ramFastSize, LocalBuilder valueLocal, LocalBuilder operandLocal, LocalBuilder scratchLocal, LocalBuilder ramBytesLocal, LocalBuilder slowLocal, LocalBuilder ticksLocal, LocalBuilder openLocal, LocalBuilder cyclesLocal, LocalBuilder cyclesResultLocal)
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
                EmitClearInstructionModifiedCr(il);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Call, JitBranchConditionalMethod);
                EmitDynamicFinish(il, raw, pc, 0, ticksLocal, openLocal, cyclesLocal, cyclesResultLocal);
                return true;
            case JitKind.Branch:
                EmitClearInstructionModifiedCr(il);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Call, JitBranchMethod);
                EmitDynamicFinish(il, raw, pc, 1, ticksLocal, openLocal, cyclesLocal, cyclesResultLocal);
                return true;
            case JitKind.RegisterBranch:
                {
                    bool toLr = ((raw >> 1) & 0x3FF) == 0x010;
                    EmitClearInstructionModifiedCr(il);
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                    il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                    il.Emit(OpCodes.Ldc_I4, toLr ? 1 : 0);
                    il.Emit(OpCodes.Ldc_I4, toLr ? 0 : 1);
                    il.Emit(OpCodes.Call, JitBranchConditionalMethod);
                    EmitDynamicFinish(il, raw, pc, 2, ticksLocal, openLocal, cyclesLocal, cyclesResultLocal);
                    return true;
                }

            case JitKind.CrLogical:
                EmitClearInstructionModifiedCr(il);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                il.Emit(OpCodes.Call, JitGroup13Method);
                EmitDynamicFinish(il, raw, pc, 3, ticksLocal, openLocal, cyclesLocal, cyclesResultLocal);
                return true;
            case JitKind.Mtmsr:
                il.Emit(OpCodes.Ldarg_0);
                EmitLoadGpr(il, Rs(raw));
                il.Emit(OpCodes.Stfld, JitMsrField);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Call, JitUpdateSignatureMethod);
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
                return EmitJitMemory(il, spec, raw, inlineRam, ramFastSize, operandLocal, valueLocal, scratchLocal, ramBytesLocal, slowLocal);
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

    private static void EmitAddInstructions(ILGenerator il, int count)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitInstructionsExecutedField);
        il.Emit(OpCodes.Ldc_I4, count);
        il.Emit(OpCodes.Conv_I8);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stfld, JitInstructionsExecutedField);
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
        bool inlineRam,
        int ramFastSize,
        LocalBuilder operandLocal,
        LocalBuilder valueLocal,
        LocalBuilder scratchLocal,
        LocalBuilder ramBytesLocal,
        LocalBuilder slowLocal)
    {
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
        if (!inlineRam || spec.Method is null)
        {
            EmitHandlerCall(il, spec, raw);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Stloc, slowLocal);
            return true;
        }

        Label slowLabel = il.DefineLabel();
        Label doneLabel = il.DefineLabel();
        il.Emit(OpCodes.Ldloc, operandLocal);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)M2Constants.MainRamBaseAddress));
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Stloc, scratchLocal);
        if (spec.MemorySize > 1)
        {
            il.Emit(OpCodes.Ldloc, operandLocal);
            il.Emit(OpCodes.Ldc_I4, spec.MemorySize - 1);
            il.Emit(OpCodes.And);
            il.Emit(OpCodes.Brtrue, slowLabel);
        }

        il.Emit(OpCodes.Ldloc, scratchLocal);
        il.Emit(OpCodes.Ldc_I4, ramFastSize - spec.MemorySize);
        il.Emit(OpCodes.Bgt_Un, slowLabel);
        if (spec.MemoryStore)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, JitRamCodePageFlagsField);
            il.Emit(OpCodes.Ldloc, scratchLocal);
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
                il.Emit(OpCodes.Ldloc, scratchLocal);
                il.Emit(OpCodes.Ldelem_U1);
            }
            else if (spec.MemorySize == 2)
            {
                EmitReadWordBytes(il, ramBytesLocal, scratchLocal, 2);
                if (spec.MemorySigned)
                {
                    il.Emit(OpCodes.Conv_I2);
                    il.Emit(OpCodes.Conv_U4);
                }
            }
            else
            {
                EmitReadWordBytes(il, ramBytesLocal, scratchLocal, 4);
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
                il.Emit(OpCodes.Ldloc, scratchLocal);
                il.Emit(OpCodes.Ldloc, valueLocal);
                il.Emit(OpCodes.Conv_U1);
                il.Emit(OpCodes.Stelem_I1);
            }
            else
            {
                EmitWriteWordBytes(il, ramBytesLocal, scratchLocal, valueLocal, spec.MemorySize);
            }

            if (spec.MemoryUpdate)
            {
                EmitStoreGpr(il, Ra(raw), operandLocal);
            }
        }

        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Stloc, slowLocal);
        il.Emit(OpCodes.Br, doneLabel);
        il.MarkLabel(slowLabel);
        EmitHandlerCall(il, spec, raw);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Stloc, slowLocal);
        il.MarkLabel(doneLabel);
        return true;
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

    private static void EmitMemorySlowPostCheck(
        ILGenerator il,
        int completedCount,
        bool conditionalOnSlow,
        LocalBuilder slowLocal,
        LocalBuilder generationLocal,
        LocalBuilder ticksLocal,
        LocalBuilder cyclesLocal,
        LocalBuilder openLocal,
        JitTimingState timingState,
        int pendingStaticTicks)
    {
        Label exitLabel = il.DefineLabel();
        Label checkGenerationLabel = il.DefineLabel();
        Label continueLabel = il.DefineLabel();
        if (conditionalOnSlow)
        {
            il.Emit(OpCodes.Ldloc, slowLocal);
            il.Emit(OpCodes.Brfalse, continueLabel);
        }

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitIrqPendingField);
        il.Emit(OpCodes.Ldc_I4, 7);
        il.Emit(OpCodes.And);
        il.Emit(OpCodes.Brfalse, checkGenerationLabel);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitMsrField);
        il.Emit(OpCodes.Ldc_I4, unchecked((int)MsrEe));
        il.Emit(OpCodes.And);
        il.Emit(OpCodes.Brtrue, exitLabel);
        il.MarkLabel(checkGenerationLabel);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, JitCodeWriteGenerationField);
        il.Emit(OpCodes.Ldloc, generationLocal);
        il.Emit(OpCodes.Bne_Un, exitLabel);
        il.Emit(OpCodes.Br, continueLabel);
        il.MarkLabel(exitLabel);
        if (pendingStaticTicks > 0)
        {
            EmitAddLocalCount(il, ticksLocal, pendingStaticTicks);
            EmitAddLocalCount(il, cyclesLocal, pendingStaticTicks);
        }

        JitTimingState exitTiming = timingState;
        EmitFlushTiming(il, ref exitTiming);
        EmitFlushCycles(il, cyclesLocal);
        EmitAddInstructions(il, completedCount);
        EmitReturnPacked(il, ticksLocal, openLocal);
        il.MarkLabel(continueLabel);
    }

    private static void EmitClearInstructionModifiedCr(ILGenerator il)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Stfld, JitInstructionModifiedCrField);
    }

    private static void EmitDynamicFinish(
        ILGenerator il,
        uint raw,
        uint pc,
        int kind,
        LocalBuilder ticksLocal,
        LocalBuilder openLocal,
        LocalBuilder cyclesLocal,
        LocalBuilder cyclesResultLocal)
    {
        il.Emit(OpCodes.Ldarg_0);
        MethodInfo finishMethod;
        switch (kind)
        {
            case 0:
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                finishMethod = JitFinishConditionalBranchMethod;
                break;
            case 1:
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                finishMethod = JitFinishBranchMethod;
                break;
            case 2:
                il.Emit(OpCodes.Ldc_I4, unchecked((int)raw));
                il.Emit(OpCodes.Ldc_I4, unchecked((int)pc));
                finishMethod = JitFinishRegisterBranchMethod;
                break;
            default:
                finishMethod = JitFinishCrLogicalMethod;
                break;
        }

        il.Emit(OpCodes.Call, finishMethod);
        il.Emit(OpCodes.Stloc, cyclesResultLocal);
        Label zeroLabel = il.DefineLabel();
        Label doneLabel = il.DefineLabel();
        il.Emit(OpCodes.Ldloc, cyclesResultLocal);
        il.Emit(OpCodes.Brfalse, zeroLabel);
        EmitAddLocal(il, cyclesLocal);
        EmitAddLocal(il, ticksLocal);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Stloc, openLocal);
        il.Emit(OpCodes.Br, doneLabel);
        il.MarkLabel(zeroLabel);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Stloc, openLocal);
        il.MarkLabel(doneLabel);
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
