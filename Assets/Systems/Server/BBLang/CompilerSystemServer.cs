#pragma warning disable CS0162 // Unreachable code detected

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Profiling;
using Vibrissa;
using Vibrissa.Compiler;
using Vibrissa.Generators.Bytecode;
using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Runtime.Bytecode;
using Vibrissa.Runtime.Debug;
using Vibrissa.Source;

[WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.LocalSimulation)]
public partial class CompilerSystemServer : SystemBase
{
    const bool EnableLogging = false;

    public static readonly CompilerSettings CompilerSettings = new(CodeGeneratorForMain.DefaultCompilerSettings)
    {
        Optimizations = OptimizationSettings.All,
        Cache = CompilerCache,
        ExternalConstants = ImmutableArray.Create(
            new ExternalConstant("memory_start", ProcessorSystemServer.UserMemoryStart)
        )
    };

    public static readonly MainGeneratorSettings GeneratorSettings = new(MainGeneratorSettings.Default)
    {
        //ILGeneratorSettings = new LanguageCore.IL.Generator.ILGeneratorSettings()
        //{
        //    AllowCrash = false,
        //    AllowHeap = false,
        //    AllowPointers = true,
        //},
    };

    public readonly Dictionary<FileId, CompiledSource<CompiledSourceVersionServer>> CompiledSources = new();

    readonly List<(Task, CancellationTokenSource)> Tasks = new();

    protected override void OnUpdate()
    {
        EntityCommandBuffer commandBuffer = default;

        foreach ((RefRO<CompilerStatusRequestRpc> command, RefRO<ReceiveRpcCommandRequest> request, Entity entity) in
            SystemAPI.Query<RefRO<CompilerStatusRequestRpc>, RefRO<ReceiveRpcCommandRequest>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
            commandBuffer.DestroyEntity(entity);

            Debug.Log($"{DebugEx.ClientPrefix} Received compilation status request for \"{command.ValueRO.FileName}\"");

            if (!CompiledSources.TryGetValue(command.ValueRO.FileName, out CompiledSource<CompiledSourceVersionServer> source))
            { continue; }

            if (command.ValueRO.Version < 0)
            {
                CompiledSourceVersionServer sourceVersion = source.Latest;
                SendCompilationStatus(sourceVersion, commandBuffer, request.ValueRO.SourceConnection);
            }
            else
            {
                CompiledSourceVersionServer? sourceVersion = source.TryGet(command.ValueRO.Version);
                if (sourceVersion is null)
                { continue; }

                SendCompilationStatus(sourceVersion, commandBuffer, request.ValueRO.SourceConnection);
            }
        }

        foreach (CompiledSource<CompiledSourceVersionServer> source in CompiledSources.Values)
        {
            foreach (CompiledSourceVersionServer sourceVersion in source.All)
            {
                lock (sourceVersion)
                {
                    switch (sourceVersion.Status)
                    {
                        case CompilationStatus.None:
                            break;
                        case CompilationStatus.Scheduled:
                            sourceVersion.Status = CompilationStatus.Compiling;
                            CancellationTokenSource cancellationTokenSource = new();
                            Tasks.Add((Task.Factory.StartNew(static v => CompileSourceTask(((FileId, bool, CompiledSource<CompiledSourceVersionServer>, CompiledSourceVersionServer, CancellationToken))v), (source.File, false, source, sourceVersion, cancellationTokenSource.Token), cancellationTokenSource.Token, TaskCreationOptions.None, TaskScheduler.Default)
                                .ContinueWith(task =>
                                {
                                    if (task.IsCanceled || (task.Exception is not null && task.Exception.InnerExceptions.Count == 1 && task.Exception.InnerExceptions[0] is TaskCanceledException))
                                    { Debug.LogWarning($"{DebugEx.ServerPrefix} Compilation task cancelled"); }
                                    else if (task.IsFaulted)
                                    {
                                        foreach (Exception? ex in task.Exception!.Flatten().InnerExceptions)
                                        {
                                            Debug.LogException(ex);
                                        }
                                    }
                                }, TaskScheduler.Default), cancellationTokenSource));
                            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
                            SendCompilationStatus(sourceVersion, commandBuffer);
                            break;
                        case CompilationStatus.Compiling:
                        case CompilationStatus.Uploading:
                        case CompilationStatus.Generating:
                            break;
                        case CompilationStatus.Generated:
                            sourceVersion.Status = CompilationStatus.Done;

                            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
                            SendCompilationStatus(sourceVersion, commandBuffer);
                            SendDiagnostics(sourceVersion, commandBuffer);
                            break;
                        case CompilationStatus.Done:
                            break;
                        default:
                            throw new UnreachableException();
                    }

                    if (sourceVersion.StatusChanged && sourceVersion.LastStatusSync + 0.5d < SystemAPI.Time.ElapsedTime)
                    {
                        if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
                        SendCompilationStatus(sourceVersion, commandBuffer);
                    }
                }
            }

            if (source.Latest.Version < source.LatestVersion)
            {
                Debug.Log($"{DebugEx.ServerPrefix} [{nameof(CompilerSystemServer)}] Source version changed ({source.Latest.Version} -> {source.LatestVersion}), recompiling \"{source.File}\"");
                CompiledSourceVersionServer v = AddEmpty(source.File, source.LatestVersion);
                if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
                SendCompilationStatus(v, commandBuffer);
            }
        }

        for (int i = 0; i < Tasks.Count; i++)
        {
            if (Tasks[i].Item1.IsCompleted)
            {
                Tasks.RemoveAtSwapBack(i--);
            }
        }
    }

    protected override void OnDestroy()
    {
        if (Tasks.Count > 0)
        {
            Debug.Log($"{DebugEx.ServerPrefix} Cancelling {Tasks.Count} compilation tasks");
            foreach ((Task task, CancellationTokenSource? cancellationTokenSource) in Tasks)
            {
                if (task.IsCompleted) continue;
                cancellationTokenSource.Cancel();
            }

            Debug.Log($"{DebugEx.ServerPrefix} Waiting for {Tasks.Count} compilation tasks to finish ...");
#pragma warning disable VSTHRD002
#pragma warning disable VSTHRD003
            Task.WaitAll(Tasks.Select(v => v.Item1).ToArray(), 10000);
#pragma warning restore VSTHRD003
#pragma warning restore VSTHRD002

            Debug.Log($"{DebugEx.ServerPrefix} Compilation tasks completed");
        }
    }

    void SendCompilationStatus(CompiledSourceVersionServer source, EntityCommandBuffer commandBuffer, Entity connectionEntity = default)
    {
        source.LastStatusSync = SystemAPI.Time.ElapsedTime;
        source.StatusChanged = false;

        if (World.Unmanaged.IsLocal()) return;

        {
            NetcodeUtils.CreateRPC(commandBuffer, World.Unmanaged, new CompilerStatusRpc()
            {
                File = source.File,
                Version = source.Version,
                Status = source.Status,
                Progress = source.Progress,
                IsSuccess = source.IsSuccess,
                UnitCommands = source.UnitCommandDefinitions?.Length ?? 0,
            }, connectionEntity);
            if (EnableLogging) Debug.Log($"{DebugEx.ServerPrefix} [{nameof(CompilerSystemServer)}] Sending compilation status for {source.File} to {source.File.Source}");
        }

        if (source.IsSuccess && source.UnitCommandDefinitions.HasValue)
        {
            FixedList64Bytes<UnitCommandParameter> parameters = new();

            for (int i = 0; i < source.UnitCommandDefinitions.Value.Length; i++)
            {
                UnitCommandDefinition item = source.UnitCommandDefinitions.Value[i];
                unsafe
                {
                    parameters.Clear();
                    parameters.AddRange(&item.Parameters, item.ParameterCount);
                }
                NetcodeUtils.CreateRPC(commandBuffer, World.Unmanaged, new UnitCommandDefinitionRpc()
                {
                    File = source.File,
                    Version = source.Version,
                    Index = i,
                    Id = item.Id,
                    Label = item.Label,
                    Parameters = parameters,
                }, connectionEntity);
            }
        }

        foreach ((FileId name, ProgressRecord<(int Current, int Total)> value) in source.SubFiles.ToArray())
        {
            NetcodeUtils.CreateRPC(commandBuffer, World.Unmanaged, new CompilerSubstatusRpc()
            {
                File = source.File,
                Version = source.Version,
                SubFileName = name,
                CurrentProgress = value.Progress.Current,
                TotalProgress = value.Progress.Total,
            }, connectionEntity);
        }
    }

    void SendDiagnostic(Diagnostic diagnostic, CompiledSourceVersionServer source, EntityCommandBuffer commandBuffer, Dictionary<Diagnostic, uint> diagnosticIds, ref uint diagnosticIdCounter, uint parent)
    {
        if (World.Unmanaged.IsLocal()) return;

        FileId file = default;
        Position position = default;

        if (diagnostic is DiagnosticAt _diagnostic)
        {
            if (_diagnostic.File is null) return;
            if (!FileId.FromUri(_diagnostic.File, out file)) return;
            position = _diagnostic.Position;
        }

        if (!diagnosticIds.TryGetValue(diagnostic, out uint id))
        {
            if (diagnosticIdCounter == uint.MaxValue) return;
            diagnosticIds.Add(diagnostic, id = diagnosticIdCounter++);
        }

        NetcodeUtils.CreateRPC(commandBuffer, World.Unmanaged, new CompilationAnalysticsRpc()
        {
            Version = source.Version,
            File = source.File,
            Id = id,
            Parent = parent,
            FileName = file,
            Position = position.Range.ToMutable(),
            AbsolutePosition = position.AbsoluteRange.ToMutable(),
            Level = diagnostic.Level,
            Message = diagnostic.Message,
        });

        foreach (Diagnostic subdiagnostic in diagnostic.SubErrors)
        {
            SendDiagnostic(subdiagnostic, source, commandBuffer, diagnosticIds, ref diagnosticIdCounter, id);
        }
    }

    void SendDiagnostics(CompiledSourceVersionServer source, EntityCommandBuffer commandBuffer)
    {
        if (World.Unmanaged.IsLocal()) return;

        Dictionary<Diagnostic, uint> diagnosticIds = new();
        uint diagnosticIdCounter = 1;

        // .ToArray() because the collection can be modified somewhere idk
        foreach (DiagnosticAt item in source.Diagnostics.Diagnostics.ToArray())
        {
            if (item.Level == DiagnosticsLevel.Error) Debug.LogWarning($"{DebugEx.ServerPrefix} [{nameof(CompilerSystemServer)}] {item}\r\n{item.GetArrows()}");

            SendDiagnostic(item, source, commandBuffer, diagnosticIds, ref diagnosticIdCounter, 0);
        }

        // .ToArray() because the collection can be modified somewhere idk
        foreach (Diagnostic item in source.Diagnostics.DiagnosticsWithoutContext.ToArray())
        {
            if (item.Level == DiagnosticsLevel.Error) Debug.LogWarning($"{DebugEx.ServerPrefix} [{nameof(CompilerSystemServer)}] {item}");

            NetcodeUtils.CreateRPC(commandBuffer, World.Unmanaged, new CompilationAnalysticsRpc()
            {
                File = source.File,
                Version = source.Version,
                Id = 0,
                Level = item.Level,
                Message = item.Message,
            });
        }
    }

    static readonly ProfilerMarker _markerCompiler = new("Compiler");
    static readonly ProfilerMarker _markerCompilerCompilation = new("Compiler.Compilation");
    static readonly ProfilerMarker _markerCompilerGeneration = new("Compiler.Generation");

    static readonly ConcurrentDictionary<Uri, CacheItem> CompilerCache = new();

    public static unsafe ImmutableArray<UserDefinedAttribute> GetUserAttributes()
    {
        return ImmutableArray.Create(
            UserDefinedAttribute.Create<CompiledStruct>("UnitCommand", ImmutableArray.Create(LiteralType.Integer, LiteralType.String), AttributeScope.Struct, static (CompiledStruct context, AttributeDecorator attribute, [NotNullWhen(false)] out PossibleDiagnostic? error) =>
            {
                error = null;
                return true;
            }),
            UserDefinedAttribute.Create<CompiledField>("Context", ImmutableArray.Create(LiteralType.String), AttributeScope.Field, static (CompiledField field, AttributeDecorator attribute, [NotNullWhen(false)] out PossibleDiagnostic? error) =>
            {
                if (!field.Context.Attributes.TryGetAttribute("UnitCommand", out _))
                {
                    error = new PossibleDiagnostic($"The struct should be flagged with [UnitCommand] attribute", attribute);
                    return false;
                }

                if (attribute.Parameters[0] is not StringLiteralExpression stringLiteral)
                {
                    error = new PossibleDiagnostic($"The struct should be flagged with [UnitCommand] attribute", attribute);
                    return false;
                }

                switch (stringLiteral.Value)
                {
                    case "position2":
                    {
                        if (!StatementCompiler.FindSize(field.Type, out int size, out error, CodeGeneratorForMain.DefaultCompilerSettings.RuntimeInfo))
                        {
                            return false;
                        }

                        if (size != sizeof(float2))
                        {
                            error = new PossibleDiagnostic($"Fields with unit command context \"{stringLiteral.Value}\" should be a size of {sizeof(float2)} (a 2D float vector) (type {field.Type} has a size of {size} bytes)");
                            return false;
                        }

                        break;
                    }
                    case "position3":
                    {
                        if (!StatementCompiler.FindSize(field.Type, out int size, out error, CodeGeneratorForMain.DefaultCompilerSettings.RuntimeInfo))
                        {
                            return false;
                        }

                        if (size != sizeof(float3))
                        {
                            error = new PossibleDiagnostic($"Fields with unit command context \"{stringLiteral.Value}\" should be a size of {sizeof(float3)} (a 3D float vector) (type {field.Type} has a size of {size} bytes)");
                            return false;
                        }

                        break;
                    }
                    default:
                    {
                        error = new PossibleDiagnostic($"Unknown unit command context \"{stringLiteral.Value}\"", stringLiteral);
                        return false;
                    }
                }

                error = null;
                return true;
            })
        );
    }

    [IgnoredByDeepProfiler]
    static void CompileSourceTask((FileId File, bool Force, CompiledSource<CompiledSourceVersionServer> Source, CompiledSourceVersionServer SourceVersion, CancellationToken CancellationToken) args)
    {
        using ProfilerMarker.AutoScope _m = _markerCompiler.Auto();

        (FileId file, bool force, CompiledSource<CompiledSourceVersionServer> source, CompiledSourceVersionServer sourceVersion, CancellationToken cancellationToken) = args;

        try
        {
            Uri sourceUri = file.ToUri();
            if (EnableLogging) Debug.Log($"{DebugEx.ServerPrefix} [{nameof(CompilerSystemServer)}] Compilation started for \"{sourceUri}\" ...");

            lock (sourceVersion)
            {
                sourceVersion.Diagnostics = new DiagnosticsCollection();
                sourceVersion.Status = CompilationStatus.Uploading;
                sourceVersion.StatusChanged = true;
            }

            List<ProgressRecord<(int, int)>> progresses = new();

            ImmutableArray<UserDefinedAttribute> attributes = GetUserAttributes();

            CompilerResult compiled = CompilerResult.MakeEmpty(sourceUri);
            BytecodeGeneratorResult generated = new()
            {
                Code = ImmutableArray<Instruction>.Empty,
                DebugInfo = null,
            };
            try
            {
                IExternalFunction[] externalFunctions = ProcessorAPI.GenerateManagedExternalFunctions();

                //Debug.Log($"{DebugEx.ServerPrefix} Compiling {sourceUri} ...");

                lock (sourceVersion)
                {
                    sourceVersion.Status = CompilationStatus.Uploading;
                    sourceVersion.StatusChanged = true;
                }

                using (ProfilerMarker.AutoScope _2 = _markerCompilerCompilation.Auto())
                {
                    compiled = StatementCompiler.CompileFile(
                        sourceUri.ToString(),
                        new CompilerSettings(CompilerSettings)
                        {
                            UserDefinedAttributes = attributes,
                            ExternalFunctions = externalFunctions.ToImmutableArray(),
                            SourceProviders = ImmutableArray.Create<ISourceProvider>(
                                new NetcodeSourceProvider(sourceVersion, progresses, EnableLogging)
                            ),
                            CancellationToken = cancellationToken,
                        },
                        sourceVersion.Diagnostics
                    );
                }

                lock (sourceVersion)
                {
                    sourceVersion.Status = CompilationStatus.Generating;
                    sourceVersion.StatusChanged = true;
                }

                cancellationToken.ThrowIfCancellationRequested();

                //Debug.Log($"{DebugEx.ServerPrefix} Generating \"{sourceUri}\" ...");

                using (ProfilerMarker.AutoScope _2 = _markerCompilerGeneration.Auto())
                {
                    generated = CodeGeneratorForMain.Generate(
                        compiled,
                        new MainGeneratorSettings(GeneratorSettings)
                        {
                            CancellationToken = cancellationToken,
                        },
                        null,
                        sourceVersion.Diagnostics
                    );
                }

                cancellationToken.ThrowIfCancellationRequested();

                //if (file.Name == "unit-6.vi")
                //{
                //    const string _out = "/home/bb/Projects/BBLang/Core/Utility/out2.il";
                //    System.IO.File.WriteAllBytes(_out, Array.Empty<byte>());
                //    using System.IO.FileStream stream = System.IO.File.OpenWrite(_out);
                //    using System.IO.StreamWriter writer = new(stream);
                //    generated.CodeEmitter.WriteTo(writer, false);
                //    Debug.Log($"Bytecode has been written to {_out}");
                //}

                //using (StreamWriter stringWriter = new($"/home/bb/Projects/BBLang/Core/out-{DateTime.Now:O}-{file.Name.ToString().Replace('/', '_')}.vi"))
                //{
                //    stringWriter.WriteLine(compiled.Stringify());
                //    if (!generated.ILGeneratorBuilders.IsDefault)
                //    {
                //        foreach (string builder in generated.ILGeneratorBuilders)
                //        {
                //            stringWriter.WriteLine(builder);
                //        }
                //    }
                //}

                //Debug.Log($"{DebugEx.ServerPrefix} {sourceUri} done");
            }
            catch (LanguageExceptionAt exception)
            {
                lock (sourceVersion)
                {
                    sourceVersion.IsSuccess = false;
                    sourceVersion.Diagnostics.Add(exception.ToDiagnostic());
                }
            }
            catch (LanguageException exception)
            {
                lock (sourceVersion)
                {
                    sourceVersion.IsSuccess = false;
                    sourceVersion.Diagnostics.Add(exception.ToDiagnostic());
                }
            }
            catch (TaskCanceledException)
            {
                Debug.LogWarning($"{DebugEx.ServerPrefix} Compilation canceled");
                lock (sourceVersion)
                {
                    sourceVersion.Status = CompilationStatus.Generated;
                    sourceVersion.StatusChanged = true;
                    sourceVersion.Progress = float.NaN;
                }
                return;
            }

            if (sourceVersion.Diagnostics.HasErrors)
            {
                lock (sourceVersion)
                {
                    //Debug.Log($"{DebugEx.ServerPrefix} Updating source version ({source.SourceFile} {source.CompiledVersion} -> {source.LatestVersion})");

                    sourceVersion.Status = CompilationStatus.Generated;
                    sourceVersion.Compiled = compiled;
                    sourceVersion.Generated = generated;
                    sourceVersion.IsSuccess = false;

                    sourceVersion.DebugInformation = new CompiledDebugInformation(null);
                    sourceVersion.Code?.Dispose();
                    sourceVersion.Code = default;
                    sourceVersion.GeneratedFunctions?.Dispose();
                    sourceVersion.GeneratedFunctions = default;
                    sourceVersion.UnitCommandDefinitions?.Dispose();
                    sourceVersion.UnitCommandDefinitions = default;

                    sourceVersion.Progress = float.NaN;
                }
            }
            else
            {
                lock (sourceVersion)
                {
                    sourceVersion.Compiled = compiled;
                    sourceVersion.Generated = generated;
                    sourceVersion.DebugInformation = new CompiledDebugInformation(generated.DebugInfo);
                    sourceVersion.Code?.Dispose();
                    sourceVersion.Code = new NativeArray<Instruction>(generated.Code.ToArray(), Allocator.Persistent);
                    sourceVersion.GeneratedFunctions?.Dispose();
                    sourceVersion.GeneratedFunctions = new NativeArray<ExternalFunctionScopedSync>(generated.GeneratedUnmanagedFunctions.ToArray(), Allocator.Persistent);

                    sourceVersion.UnitCommandDefinitions?.Dispose();
                    List<UnitCommandDefinition> commandDefinitions = new();
                    foreach (CompiledStruct @struct in sourceVersion.Compiled.Structs)
                    {
                        if (!@struct.Definition.Attributes.TryGetAttribute("UnitCommand", out AttributeDecorator? structAttribute))
                        { continue; }

                        if (structAttribute.Parameters[0] is not IntLiteralExpression idArgument) continue;
                        if (structAttribute.Parameters[1] is not StringLiteralExpression nameArgument) continue;

                        FixedList32Bytes<UnitCommandParameter> parameterTypes = new();
                        bool ok = true;

                        foreach (CompiledField field in @struct.Fields)
                        {
                            if (!field.Definition.Attributes.TryGetAttribute("Context", out AttributeDecorator? attribute)) continue;
                            if (attribute.Parameters[0] is not StringLiteralExpression stringLiteral) continue;
                            switch (stringLiteral.Value)
                            {
                                case "position2":
                                    parameterTypes.Add(UnitCommandParameter.Position2);
                                    break;
                                case "position3":
                                    parameterTypes.Add(UnitCommandParameter.Position3);
                                    break;
                                default:
                                    Debug.LogError($"{DebugEx.ServerPrefix} Invalid unit command field context `{stringLiteral.Value}`");
                                    ok = false;
                                    break;
                            }
                        }

                        if (!ok) continue;

                        commandDefinitions.Add(new(idArgument.Value, nameArgument.Value, parameterTypes));
                    }
                    sourceVersion.UnitCommandDefinitions = new(commandDefinitions.ToArray(), Allocator.Persistent);

                    sourceVersion.Status = CompilationStatus.Generated;
                    //Debug.Log($"{DebugEx.ServerPrefix} Updating source version ({source.SourceFile} {source.CompiledVersion} -> {source.LatestVersion})");
                    sourceVersion.IsSuccess = true;
                    sourceVersion.Progress = float.NaN;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            lock (sourceVersion)
            {
                sourceVersion.Status = CompilationStatus.Generated;
                sourceVersion.StatusChanged = true;
                sourceVersion.IsSuccess = false;
                sourceVersion.Progress = float.NaN;
            }
        }
    }

    public CompiledSourceVersionServer AddEmpty(FileId file, long version)
    {
        return CompiledSources.Ensure(file, () => new(file, version)).AddOrReplace(CompiledSourceVersionServer.CreateEmpty(file, version));
    }
}
