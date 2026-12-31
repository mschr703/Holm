using System;
using System.Collections.Generic;
using System.Threading;

namespace Holm.Platform;

public readonly record struct ClaudeMeter(int WindowMinutes, double Percent, DateTime? ResetsAt);

/// <summary>Numeric readings only. The first entry is the meter Claude displays on its usage button.</summary>
public interface IClaudeDesktopPlatform
{
    bool IsForeground { get; }
    IReadOnlyList<ClaudeMeter> Read(CancellationToken cancellation);
}
