using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.UIElements;
using Vibrissa;

public class ScriptsManager : Singleton<ScriptsManager>, IUISetup, IUICleanup
{
    float refreshAt;

    [Header("UI")]
    [SerializeField, NotNull] VisualTreeAsset? SourceItem = default;
    [SerializeField, NotNull] VisualTreeAsset? ProgressItem = default;
    [SerializeField, NotNull] VisualTreeAsset? DiagnosticsItem = default;

    [NotNull] SourcesSchema? ui = default;
    int _localConnectionId = -1;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.O) && (!UI.IsUIFocused || ui.IsVisible()))
        {
            if (ui.IsVisible())
            {
                UIManager.Instance.CloseUI(this);
                return;
            }
            else if (!UIManager.Instance.AnyUIVisible)
            {
                UIManager.Instance.OpenUI(UIManager.Instance.Scripts)
                    .Setup(this);
            }
        }

        if (!ui.IsVisible()) return;

        if (UIManager.Instance.GrapESC())
        {
            UIManager.Instance.CloseUI(this);
            return;
        }

        if (Time.time >= refreshAt)
        {
            RefreshUI();
            refreshAt = Time.time + .2f;
        }
    }

    public void Setup(VisualElement _ui)
    {
        ui = new(_ui);

        refreshAt = Time.time + .2f;

        ui.ScrollSources.Clear();

        if (ConnectionManager.ClientOrDefaultWorld.IsClient())
        {
            if (ConnectionManager.ClientOrDefaultWorld.Unmanaged.GetSystem<PlayerSystemClient>().TryGetLocalPlayer(out RealPlayer player))
            {
                _localConnectionId = player.ConnectionId;
            }
            else
            {
                _localConnectionId = -1;
            }
        }
        else
        {
            _localConnectionId = 0;
        }

        RefreshUI();
    }

    public static void SyncDiagnosticItems(VisualElement container, IReadOnlyCollection<Diagnostic> diagnostics, DiagnosticsLevel parentLevel, VisualTreeAsset itemAsset, int? localConnectionId)
    {
        container.SyncList<Diagnostic, TerminalDiagnosticsItemSchema>(
            diagnostics,
            itemAsset,
            (item, element, recycled) =>
            {
                element.Root.userData = item;
                DiagnosticsLevel fixedLevel = item.Level > parentLevel ? item.Level : parentLevel;

                element.DiagnosticIcon.text = fixedLevel switch
                {
                    DiagnosticsLevel.Error => "\uf06a",
                    DiagnosticsLevel.Warning => "\uf071",
                    DiagnosticsLevel.Information => "\uf05a",
                    DiagnosticsLevel.Hint => "\uf0eb",
                    DiagnosticsLevel.OptimizationNotice => "\uf129",
                    DiagnosticsLevel.FailedOptimization => "\uf129",
                    _ => throw new UnreachableException(),
                };
                element.DiagnosticIcon.SetExclusiveClass(fixedLevel switch
                {
                    DiagnosticsLevel.Error => "error",
                    DiagnosticsLevel.Warning => "warning",
                    DiagnosticsLevel.Information => "info",
                    DiagnosticsLevel.Hint => "secondary",
                    DiagnosticsLevel.OptimizationNotice => "secondary",
                    DiagnosticsLevel.FailedOptimization => "secondary",
                    _ => throw new UnreachableException(),
                }, new string[] { "error", "warning", "secondary", "info" });

                element.DiagnosticLabel.text = item.Message;

                if (item is DiagnosticAt diagnosticAt)
                {
                    bool isLocal = false;
                    string? file = localConnectionId.HasValue ? FileChunkManagerSystem.ResolveFileUI(diagnosticAt.File, localConnectionId.Value, out isLocal) : diagnosticAt.File.ToString();
                    if (isLocal)
                    {
                        //element.DiagnosticButtonVscode.style.display = DisplayStyle.Flex;
                        //var b = element.DiagnosticButtonVscode;
                        //element.DiagnosticButtonVscode.clickable = new Clickable(() =>
                        //{
                        //    Application.OpenURL($"vscode://file/{HttpUtility.UrlPathEncode(localPath)}:{diagnosticAt.Position.Range.Start.ToStringMin()}");
                        //});
                    }
                    element.DiagnosticLocationRemote.style.display = isLocal ? DisplayStyle.None : DisplayStyle.Flex;
                    element.DiagnosticLocation.style.display = DisplayStyle.Flex;
                    element.DiagnosticLocation.text = $"{file}:{diagnosticAt.Position.Range.Start.ToReadable()}";
                }
                else
                {
                    element.DiagnosticLocationRemote.style.display = DisplayStyle.None;
                    element.DiagnosticLocation.style.display = DisplayStyle.None;
                    element.DiagnosticLocation.text = string.Empty;
                }

                if (item.SubErrors.Any())
                {
                    SyncDiagnosticItems(element.DiagnosticFoldout, item.SubErrors, fixedLevel, itemAsset, localConnectionId);
                }
                else
                {
                    element.DiagnosticFoldout.style.display = DisplayStyle.None;
                }
            });
    }

    void SyncDiagnosticItems(VisualElement container, IReadOnlyCollection<Diagnostic> diagnostics, DiagnosticsLevel parentLevel)
    {
        SyncDiagnosticItems(container, diagnostics, parentLevel, DiagnosticsItem, _localConnectionId);
    }

    public void RefreshUI()
    {
        IEnumerable<ICompiledSourceVersion> sources = (IEnumerable<ICompiledSourceVersion>?)ConnectionManager.ClientWorld?.GetSystem<CompilerSystemClient>().Sources.Values.Select(v => v.Latest) ?? ConnectionManager.ServerOrDefaultWorld.GetSystem<CompilerSystemServer>().CompiledSources.Values.Select(v => v.Latest);

        ui.ScrollSources.SyncList(sources, SourceItem, (source, _e, recycled) =>
        {
            SourceItemSchema e = new(_e);

            e.SourceUri.text = FileChunkManagerSystem.ResolveFileUI(source.File.ToUri(), _localConnectionId, out _);

            if (source.Status == CompilationStatus.Done)
            {
                Diagnostic[] d = source.Diagnostics.Where(v => v.Level is not DiagnosticsLevel.OptimizationNotice and not DiagnosticsLevel.FailedOptimization).ToArray();
                if (d.Length == 0)
                {
                    e.FoldoutDiagnostics.style.display = DisplayStyle.None;
                }
                else
                {
                    e.FoldoutDiagnostics.style.display = DisplayStyle.Flex;
                    SyncDiagnosticItems(e.ScrollDiagnostics, d, default);
                }
            }
            else
            {
                e.FoldoutDiagnostics.style.display = DisplayStyle.None;
            }

            if (source.Status != CompilationStatus.Done && !float.IsNaN(source.Progress))
            {
                e.ScrollProgresses.SyncList(source.SubFiles.ToArray(), ProgressItem, (file, element, recycled) =>
                {
                    ProgressBar progressBar = element.Q<ProgressBar>();
                    progressBar.title = file.Key.Name.ToString();
                    progressBar.value = file.Value.Progress.Total == 0 ? 0f : (float)file.Value.Progress.Current / file.Value.Progress.Total;
                });
            }
            else
            {
                e.ScrollProgresses.Clear();
            }

            e.StatusIcon.text = source.Status switch
            {
                CompilationStatus.None => "\uf29c",
                CompilationStatus.Scheduled => "\uf192",
                CompilationStatus.Uploading => "\uf01b",
                CompilationStatus.Compiling => "\udb86\udd78",
                CompilationStatus.Generating => "\udb86\udd78",
                CompilationStatus.Generated => "\udb86\udd78",
                CompilationStatus.Done => source.IsSuccess ? "\uf05d" : "\uf05c",
                _ => throw new UnreachableException(),
            };
            e.StatusIcon.tooltip = source.Status switch
            {
                CompilationStatus.None => null,
                CompilationStatus.Scheduled => "Secuedued",
                CompilationStatus.Uploading => "Uploading",
                CompilationStatus.Compiling => "Compiling",
                CompilationStatus.Generating => "Generating",
                CompilationStatus.Generated => "Generated",
                CompilationStatus.Done => source.IsSuccess ? "Success" : "Failed",
                _ => throw new UnreachableException(),
            };
            e.StatusIcon.SetExclusiveClass(source.Status == CompilationStatus.Done ? source.IsSuccess ? "success" : "error" : null, new string[] { "error", "warning", "success" });

            e.ButtonCompile.clickable = new Clickable(() =>
            {
                World world = ConnectionManager.ClientOrDefaultWorld;

                if (world.IsServer())
                {
                    Debug.LogError($"Not implemented");
                    return;
                }

                NetcodeUtils.CreateRPC(world.Unmanaged, new SetProcessorSourceRequestRpc()
                {
                    Source = source.File.Name,
                    Entity = default,
                    IsHotReload = false,
                });
            });

            e.ButtonHotreload.clickable = new Clickable(() =>
            {
                World world = ConnectionManager.ClientOrDefaultWorld;

                if (world.IsServer())
                {
                    Debug.LogError($"Not implemented");
                    return;
                }

                NetcodeUtils.CreateRPC(world.Unmanaged, new SetProcessorSourceRequestRpc()
                {
                    Source = source.File.Name,
                    Entity = default,
                    IsHotReload = true,
                });
            });

            Tooltips.Instance.Reregister(e.Root);
        });
    }

    public void Cleanup()
    {
        refreshAt = float.PositiveInfinity;
        ui.ScrollSources.Clear();
        ui = null;
    }
}
