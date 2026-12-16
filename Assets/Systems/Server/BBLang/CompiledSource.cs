using System;
using System.Collections.Generic;

public sealed class CompiledSource<TSourceVersion> where TSourceVersion : ICompiledSourceVersion
{
    readonly List<TSourceVersion> _versions = new();

    public readonly FileId File;
    public long LatestVersion;
    public bool IsHotReload;

    public CompiledSource(FileId file, long latestVersion)
    {
        File = file;
        LatestVersion = latestVersion;
    }

    public TSourceVersion Latest => _versions[^1];
    public IReadOnlyList<TSourceVersion> All => _versions;

    public TSourceVersion Get(long version)
    {
        return TryGet(version) ?? throw new UnreachableException($"Compiled source of \"{File}\" with version {version} doesn't exists");
    }

    public TSourceVersion? TryGet(long version)
    {
        foreach (TSourceVersion item in _versions)
        {
            if (item.Version == version) return item;
        }
        return default;
    }

    public TSourceVersion AddOrReplace(TSourceVersion sourceVersion)
    {
        int i = 0;
        for (; i < _versions.Count; i++)
        {
            if (_versions[i].Version == sourceVersion.Version)
            {
                return _versions[i] = sourceVersion;
            }

            if (_versions[i].Version > sourceVersion.Version) break;
        }
        _versions.Insert(i, sourceVersion);
        return sourceVersion;
    }
}
