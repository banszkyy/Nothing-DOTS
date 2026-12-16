using System.Collections.Generic;
using Vibrissa;

public interface ICompiledSourceVersion
{
    FileId File { get; }
    long Version { get; }
    CompilationStatus Status { get; }
    float Progress { get; }
    bool IsSuccess { get; }
    IEnumerable<Diagnostic> Diagnostics { get; }
    IReadOnlyDictionary<FileId, ProgressRecord<(int Current, int Total)>> SubFiles { get; }
}
