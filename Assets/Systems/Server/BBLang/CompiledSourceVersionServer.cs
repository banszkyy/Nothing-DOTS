using System.Collections.Generic;
using System.Linq;
using Vibrissa;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Compiler;
using Unity.Collections;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Runtime.Debug;

public class CompiledSourceVersionServer : ICompiledSourceVersion
{
    public readonly FileId File;
    public readonly long Version;

    public CompilationStatus Status;
    public float Progress;
    public bool StatusChanged;
    public double LastStatusSync;

    public bool IsSuccess;

    public NativeArray<Instruction>? Code;
    public NativeArray<ExternalFunctionScopedSync>? GeneratedFunctions;
    public NativeArray<UnitCommandDefinition>? UnitCommandDefinitions;
    public CompiledDebugInformation DebugInformation;
    public DiagnosticsCollection Diagnostics;
    public CompilerResult Compiled;
    public BytecodeGeneratorResult Generated;
    public Dictionary<FileId, ProgressRecord<(int Current, int Total)>> SubFiles;

    FileId ICompiledSourceVersion.File => File;
    long ICompiledSourceVersion.Version => Version;
    CompilationStatus ICompiledSourceVersion.Status => Status;
    float ICompiledSourceVersion.Progress => Progress;
    bool ICompiledSourceVersion.IsSuccess => IsSuccess;
    IEnumerable<Diagnostic> ICompiledSourceVersion.Diagnostics => Diagnostics.Diagnostics.Append(Diagnostics.DiagnosticsWithoutContext);
    IReadOnlyDictionary<FileId, ProgressRecord<(int Current, int Total)>> ICompiledSourceVersion.SubFiles => SubFiles;

    public CompiledSourceVersionServer(
        FileId sourceFile,
        long version,
        CompilationStatus status,
        float progress,
        bool isSuccess,
        NativeArray<Instruction>? code,
        NativeArray<UnitCommandDefinition>? unitCommandDefinitions,
        CompiledDebugInformation debugInformation,
        DiagnosticsCollection diagnostics)
    {
        File = sourceFile;
        Version = version;
        Progress = progress;
        IsSuccess = isSuccess;
        Code = code;
        UnitCommandDefinitions = unitCommandDefinitions;
        DebugInformation = debugInformation;
        Diagnostics = diagnostics;
        Status = status;
        Compiled = CompilerResult.MakeEmpty(sourceFile.ToUri());
        SubFiles = new();
    }

    public static CompiledSourceVersionServer CreateEmpty(FileId file, long version) => new(
        sourceFile: file,
        version: version,
        status: CompilationStatus.Scheduled,
        progress: 0f,
        isSuccess: false,
        code: default,
        unitCommandDefinitions: default,
        debugInformation: default,
        diagnostics: new DiagnosticsCollection()
    );

    public override string ToString() => $"{File}@{Version}";
}
