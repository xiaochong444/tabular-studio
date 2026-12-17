using System.Diagnostics;

namespace TabularStudio.Git;

public sealed record GitFileStatus(string Path, string IndexStatus, string WorkTreeStatus, bool IsStaged, bool IsUntracked);

public sealed record GitStatusSnapshot(
    bool IsGitRepository,
    string? RepositoryRoot,
    string? CurrentBranch,
    int Ahead,
    int Behind,
    IReadOnlyList<GitFileStatus> Files,
    string? Error = null);

public sealed record GitCommandResult(bool Success, string Output, string Error, int ExitCode);

/// <summary>
/// Clean Git CLI wrapper powering the IDE Git Changes panel for TMDL / PBIP / Folder source control.
/// </summary>
public sealed class GitCliService
{
    public async Task<GitStatusSnapshot> GetStatusAsync(string workingDirectory, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            return new GitStatusSnapshot(false, null, null, 0, 0, [], "Directory does not exist.");

        var rootRes = await RunGitAsync(workingDirectory, "rev-parse --show-toplevel", ct);
        if (!rootRes.Success)
            return new GitStatusSnapshot(false, null, null, 0, 0, [], "Not a Git repository.");

        var repoRoot = rootRes.Output.Trim();
        var statusRes = await RunGitAsync(repoRoot, "status --porcelain=v1 -b", ct);
        if (!statusRes.Success)
            return new GitStatusSnapshot(true, repoRoot, null, 0, 0, [], statusRes.Error);

        string? branch = null;
        int ahead = 0, behind = 0;
        var files = new List<GitFileStatus>();

        foreach (var rawLine in statusRes.Output.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrEmpty(rawLine)) continue;
            if (rawLine.StartsWith("## "))
            {
                var header = rawLine[3..];
                var dots = header.IndexOf("...", StringComparison.Ordinal);
                branch = dots >= 0 ? header[..dots] : header.Split(' ')[0];
                var aIdx = header.IndexOf("ahead ", StringComparison.Ordinal);
                if (aIdx >= 0) int.TryParse(new string(header[(aIdx + 6)..].TakeWhile(char.IsDigit).ToArray()), out ahead);
                var bIdx = header.IndexOf("behind ", StringComparison.Ordinal);
                if (bIdx >= 0) int.TryParse(new string(header[(bIdx + 7)..].TakeWhile(char.IsDigit).ToArray()), out behind);
                continue;
            }

            if (rawLine.Length >= 4)
            {
                var x = rawLine[0].ToString();
                var y = rawLine[1].ToString();
                var path = rawLine[3..].Trim();
                bool untracked = x == "?" && y == "?";
                bool staged = !untracked && x != " ";
                files.Add(new GitFileStatus(path, x, y, staged, untracked));
            }
        }

        return new GitStatusSnapshot(true, repoRoot, branch, ahead, behind, files);
    }

    public Task<GitCommandResult> StageFileAsync(string repoPath, string filePath, CancellationToken ct = default) =>
        RunGitAsync(repoPath, $"add -- \"{filePath}\"", ct);

    public Task<GitCommandResult> UnstageFileAsync(string repoPath, string filePath, CancellationToken ct = default) =>
        RunGitAsync(repoPath, $"restore --staged -- \"{filePath}\"", ct);

    public Task<GitCommandResult> DiscardFileAsync(string repoPath, string filePath, CancellationToken ct = default) =>
        RunGitAsync(repoPath, $"checkout -- \"{filePath}\"", ct);

    public Task<GitCommandResult> CommitAsync(string repoPath, string message, bool stageAll = false, CancellationToken ct = default)
    {
        var safeMsg = message.Replace("\"", "\\\"");
        var args = stageAll ? $"commit -a -m \"{safeMsg}\"" : $"commit -m \"{safeMsg}\"";
        return RunGitAsync(repoPath, args, ct);
    }

    public Task<GitCommandResult> GetDiffAsync(string repoPath, string? filePath = null, CancellationToken ct = default) =>
        RunGitAsync(repoPath, string.IsNullOrWhiteSpace(filePath) ? "diff" : $"diff -- \"{filePath}\"", ct);

    public Task<GitCommandResult> PullAsync(string repoPath, CancellationToken ct = default) =>
        RunGitAsync(repoPath, "pull", ct);

    public Task<GitCommandResult> PushAsync(string repoPath, CancellationToken ct = default) =>
        RunGitAsync(repoPath, "push", ct);

    private static async Task<GitCommandResult> RunGitAsync(string workingDirectory, string arguments, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start git process.");
            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return new GitCommandResult(proc.ExitCode == 0, await outTask, await errTask, proc.ExitCode);
        }
        catch (Exception ex)
        {
            return new GitCommandResult(false, string.Empty, ex.Message, -1);
        }
    }
}
