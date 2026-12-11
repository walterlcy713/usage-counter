using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Claude;

public enum PollDecision
{
    /// <summary>Claude Code's cache was fresh enough; nothing was spawned.</summary>
    UsedCache,
    /// <summary>The cache was stale, so <c>/usage</c> was run.</summary>
    RanCommand,
    /// <summary>No OAuth login in the global state file; nothing was spawned.</summary>
    NotLoggedIn,
    /// <summary>The <c>claude auth status</c> pre-check said the CLI is signed out; nothing was spawned.</summary>
    CliSignedOut,
    /// <summary>The pre-check timed out or was unreadable; nothing was spawned this interval.</summary>
    AuthUnknown,
    /// <summary>The state file was unreadable (half-written, locked); this interval is skipped, nothing spawned.</summary>
    StateUnreadable,
}

/// <param name="AuthBefore">The pre-check result, when one ran.</param>
/// <param name="AuthAfter">The post-check result, when a spawn ran.</param>
public sealed record PollReport(
    PollDecision Decision,
    TimeSpan? CacheAgeBefore,
    UsageCommandResult? Command,
    Snapshot? Snapshot,
    AuthState? AuthBefore = null,
    AuthState? AuthAfter = null);

/// <summary>
/// Opt-in Claude usage polling: prefer Claude Code's own cached Usage, and only spawn
/// <c>claude -p "/usage"</c> (which refreshes that cache) when the cache is older than
/// <paramref name="maxCacheAge"/>. Spawns are kept rare because each one may refresh the login.
/// Every spawn is guarded by <c>claude auth status</c> (decision 020): not signed in, or unknown, means no
/// spawn; signed in before but signed out after means <see cref="UsageCommandOutcome.SignedOutDuringPoll"/>.
/// </summary>
/// <param name="runCommand">Runs <c>claude -p "/usage"</c> (a fake in tests).</param>
/// <param name="checkAuth">Runs <c>claude auth status</c> (a fake in tests).</param>
/// <param name="cliAvailable">False when no CLI is installed: reported as CliNotFound without any process.</param>
/// <param name="inflightMarker">
/// A file written just before the spawn and removed after a signed-in post-check, so a post-check lost to an
/// App exit is redone at the next start. After a signed-out post-check it stays until the handler has
/// auto-disabled polling and removed it (then calls <see cref="AcknowledgeSignOut"/>); meanwhile
/// <see cref="SignOutReported"/> keeps a waiting poll from reporting the same sign-out twice. After an
/// Unknown post-check it stays for the next start.
/// </param>
public sealed class ClaudeUsagePoller(
    string stateFile,
    Func<CancellationToken, Task<UsageCommandResult>> runCommand,
    Func<CancellationToken, Task<AuthState>> checkAuth,
    TimeSpan maxCacheAge,
    Func<bool> cliAvailable,
    string? inflightMarker = null)
{
    /// <summary>
    /// One spawn at a time, process-wide: held from the pre-check to the post-check. A started CLI is never
    /// killed on cancel, so without it a reconfigured loop could start a second <c>/usage</c> alongside it.
    /// </summary>
    public static readonly SemaphoreSlim SpawnGate = new(1, 1);

    private static int _signOutReported;

    /// <summary>
    /// A post-check reported SignedOutDuringPoll that the handler has not acknowledged yet. While set, a
    /// signed-out pre-check with the marker still present is a plain CliSignedOut, not a second sign-out.
    /// </summary>
    public static bool SignOutReported => Volatile.Read(ref _signOutReported) == 1;

    /// <summary>The handler auto-disabled polling and deleted the marker: later markers count again.</summary>
    public static void AcknowledgeSignOut() => Interlocked.Exchange(ref _signOutReported, 0);

    /// <summary>The real thing: <paramref name="command"/> guarded by the real <c>claude auth status</c>.</summary>
    public ClaudeUsagePoller(string stateFile, ClaudeUsageCommand command, TimeSpan maxCacheAge, string? configDirOverride = null,
        string? inflightMarker = null)
        : this(stateFile,
            command.RunAsync,
            ct => ClaudePaths.FindCli() is { } cli
                ? ClaudeAuthStatus.CheckAsync(cli, configDirOverride, ClaudeAuthStatus.DefaultTimeout, ct)
                : Task.FromResult(AuthState.Unknown),
            maxCacheAge,
            () => ClaudePaths.FindCli() is not null,
            inflightMarker)
    {
    }

    /// <summary>
    /// <c>claude auth status</c> alone, under <see cref="SpawnGate"/> so it never overlaps a spawn: the check
    /// while waiting for a sign-in. A failing check is Unknown; a cancelled waiter throws before any process.
    /// </summary>
    public async Task<AuthState> CheckAuthAsync(CancellationToken cancellationToken)
    {
        await SpawnGate.WaitAsync(cancellationToken);
        try
        {
            return await checkAuth(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return AuthState.Unknown;
        }
        finally
        {
            SpawnGate.Release();
        }
    }

    public async Task<PollReport> PollAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var before = ClaudeUsageCache.TryRead(stateFile);
        if (before is null)
            return new PollReport(PollDecision.StateUnreadable, null, null, null);
        if (before.AccountUuid is null)
            return new PollReport(PollDecision.NotLoggedIn, null, null, null);

        var cacheAge = now - before.Cached?.ObservedAt;
        if (before.Cached is not null && cacheAge <= maxCacheAge)
            return new PollReport(PollDecision.UsedCache, cacheAge, null, before.Cached);

        if (!cliAvailable())
        {
            var notFound = new UsageCommandResult(UsageCommandOutcome.CliNotFound, null, TimeSpan.Zero, [], null);
            return new PollReport(PollDecision.RanCommand, cacheAge, notFound, null);
        }

        // A cancelled waiter throws here, before any process.
        await SpawnGate.WaitAsync(cancellationToken);
        try
        {
            // Another poll may have refreshed the cache while this one waited.
            if (ClaudeUsageCache.TryRead(stateFile) is { AccountUuid: not null, Cached: { } refreshed }
                && now - refreshed.ObservedAt <= maxCacheAge)
                return new PollReport(PollDecision.UsedCache, now - refreshed.ObservedAt, null, refreshed);
            return await PreCheckSpawnPostCheckAsync(before, cacheAge, now, cancellationToken);
        }
        finally
        {
            SpawnGate.Release();
        }
    }

    private async Task<PollReport> PreCheckSpawnPostCheckAsync(ClaudeUsageCacheState before, TimeSpan? cacheAge, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var authBefore = await checkAuth(cancellationToken);
        if (authBefore == AuthState.SignedOut && ClaudeSpawnMarker.Exists(inflightMarker) && !SignOutReported)
        {
            // A spawn whose post-check never confirmed the sign-in, and now the CLI is signed out: treat it as a
            // sign-out during that poll. The marker stays for the handler to remove after the auto-disable.
            var signedOut = new UsageCommandResult(UsageCommandOutcome.SignedOutDuringPoll, null, TimeSpan.Zero, [],
                "pre-check signed out with claude-spawn-inflight present");
            Volatile.Write(ref _signOutReported, 1); // a waiting poll on this route reports plain CliSignedOut
            return new PollReport(PollDecision.CliSignedOut, cacheAge, signedOut, before.Cached, authBefore);
        }
        if (authBefore == AuthState.SignedOut)
            return new PollReport(PollDecision.CliSignedOut, cacheAge, null, before.Cached, authBefore);
        if (authBefore == AuthState.Unknown)
            return new PollReport(PollDecision.AuthUnknown, cacheAge, null, before.Cached, authBefore);

        // The last point where a cancel still prevents the spawn.
        cancellationToken.ThrowIfCancellationRequested();
        WriteMarker(now);

        // From here on the post-check runs whatever happens: a failing or cancelled run becomes a Failed
        // result instead of an exception, the state read cannot throw, and the post-check ignores the
        // cancel (its own 10 s timeout bounds it).
        UsageCommandResult result;
        try
        {
            result = await runCommand(cancellationToken)
                ?? new UsageCommandResult(UsageCommandOutcome.Failed, null, TimeSpan.Zero, [], "no result");
        }
        catch (Exception e)
        {
            result = new UsageCommandResult(UsageCommandOutcome.Failed, null, TimeSpan.Zero, [], $"{e.GetType().Name}: {e.Message}");
        }
        var snapshot = SnapshotAfter(result, before.Cached, now);
        AuthState authAfter;
        try
        {
            authAfter = await checkAuth(CancellationToken.None);
        }
        catch (Exception)
        {
            authAfter = AuthState.Unknown;
        }
        if (authAfter == AuthState.SignedOut)
        {
            result = result with
            {
                Outcome = UsageCommandOutcome.SignedOutDuringPoll,
                Detail = $"command outcome {result.Outcome}{(result.Detail is null ? "" : ": " + result.Detail)}",
            };
            // Set while the gate is still held, so a waiting poll's signed-out pre-check is a plain CliSignedOut
            // rather than a second SignedOutDuringPoll (one auto-disable, one toast). The marker stays until the
            // handler has auto-disabled, so an App exit before that still redoes the check at the next start.
            Volatile.Write(ref _signOutReported, 1);
        }
        else if (authAfter == AuthState.SignedIn)
        {
            // Only a confirmed sign-in clears the marker; after Unknown the next start checks again.
            ClaudeSpawnMarker.Delete(inflightMarker);
        }
        return new PollReport(PollDecision.RanCommand, cacheAge, result, snapshot, authBefore, authAfter);
    }

    private void WriteMarker(DateTimeOffset now) => ClaudeSpawnMarker.Write(inflightMarker, now);

    /// <summary>
    /// A refreshed cache beats the text: it has exact Reset times, and the run can refresh it
    /// even when the text came back header-only. If the cache was not refreshed, a successful
    /// <c>/usage</c> silently answered from that same cache (its fallback when the endpoint
    /// fails), so the old observation time is the honest one.
    /// </summary>
    private Snapshot? SnapshotAfter(UsageCommandResult result, Snapshot? cachedBefore, DateTimeOffset now)
    {
        var after = ClaudeUsageCache.TryRead(stateFile)?.Cached;
        if (after is not null && (cachedBefore is null || after.ObservedAt > cachedBefore.ObservedAt))
            return after;

        if (result.Outcome != UsageCommandOutcome.Ok)
            return null;

        return cachedBefore
            ?? new Snapshot(Provider.ClaudeCode, now, SnapshotSource.ClaudeUsageCommand, result.Windows);
    }
}
