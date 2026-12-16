using System.Collections.Generic;
using Unity.Collections;
using Vibrissa;
using Vibrissa.Runtime.Bytecode;

public class CompiledSourceClient : ICompiledSourceVersion
{
    public readonly FileId File;
    public long Version;
    public CompilationStatus Status;

    public float Progress;

    public bool IsSuccess;

    public NativeArray<ExternalFunctionScopedSync>? GeneratedFunction;
    public NativeArray<UnitCommandDefinition>? UnitCommandDefinitions;
    public List<ClientSimpleDiagnostic> ClientDiagnostics;
    public Dictionary<FileId, ProgressRecord<(int Current, int Total)>> SubFiles;
    public readonly List<CompilationAnalysticsRpc> OrphanDiagnostics = new();

    FileId ICompiledSourceVersion.File => File;
    long ICompiledSourceVersion.Version => Version;
    CompilationStatus ICompiledSourceVersion.Status => Status;
    float ICompiledSourceVersion.Progress => Progress;
    bool ICompiledSourceVersion.IsSuccess => IsSuccess;
    IEnumerable<Diagnostic> ICompiledSourceVersion.Diagnostics => ClientDiagnostics;
    IReadOnlyDictionary<FileId, ProgressRecord<(int Current, int Total)>> ICompiledSourceVersion.SubFiles => SubFiles;

    public CompiledSourceClient(
        FileId sourceFile,
        long version,
        CompilationStatus status,
        float progress,
        bool isSuccess,
        NativeArray<UnitCommandDefinition>? unitCommandDefinitions)
    {
        File = sourceFile;
        Version = version;
        Progress = progress;
        IsSuccess = isSuccess;
        UnitCommandDefinitions = unitCommandDefinitions;
        Status = status;
        SubFiles = new();
        ClientDiagnostics = new();
    }

    public override string ToString() => $"{File}@{Version}";
}
