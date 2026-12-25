using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CertManager.Core.Models;

namespace CertManager.Infrastructure.Hooks;

public interface IRenewalHookExecutor
{
    Task<HookExecutionResult> ExecuteHookAsync(
        RenewalHookConfig config, 
        string domain, 
        string thumbprint, 
        string? pfxPath = null, 
        DateTime? expires = null, 
        CancellationToken cancellationToken = default);
}

public class RenewalHookExecutor : IRenewalHookExecutor
{
    public async Task<HookExecutionResult> ExecuteHookAsync(
        RenewalHookConfig config, 
        string domain, 
        string thumbprint, 
        string? pfxPath = null, 
        DateTime? expires = null, 
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        var sw = Stopwatch.StartNew();
        var result = new HookExecutionResult
        {
            HookId = config.Id,
            HookName = config.Name
        };

        if (string.IsNullOrWhiteSpace(config.ScriptOrTarget))
        {
            result.Success = false;
            result.StandardError = "Script or target command is not specified.";
            return result;
        }

        string rawArgs = config.Arguments ?? string.Empty;
        string resolvedDomain = domain ?? string.Empty;
        string resolvedThumbprint = thumbprint ?? string.Empty;
        string resolvedPfx = pfxPath ?? string.Empty;
        string resolvedExpires = expires?.ToString("yyyy-MM-dd") ?? string.Empty;

        string resolvedArgs = rawArgs
            .Replace("{Domain}", resolvedDomain, StringComparison.OrdinalIgnoreCase)
            .Replace("{Thumbprint}", resolvedThumbprint, StringComparison.OrdinalIgnoreCase)
            .Replace("{PfxPath}", resolvedPfx, StringComparison.OrdinalIgnoreCase)
            .Replace("{Expires}", resolvedExpires, StringComparison.OrdinalIgnoreCase);

        string target = config.ScriptOrTarget.Trim();

        try
        {
            switch (config.HookType)
            {
                case RenewalHookType.WindowsServiceRestart:
                    await ExecuteServiceRestartAsync(target, config.TimeoutSeconds, result, cancellationToken);
                    break;

                case RenewalHookType.PowerShellScript:
                    if (target.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) && !File.Exists(target))
                    {
                        result.Success = false;
                        result.StandardError = $"PowerShell script file '{target}' not found.";
                        return result;
                    }
                    await ExecuteProcessAsync("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{target}\" {resolvedArgs}", config.TimeoutSeconds, result, cancellationToken);
                    break;

                case RenewalHookType.BatchScript:
                    if ((target.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) && !File.Exists(target))
                    {
                        result.Success = false;
                        result.StandardError = $"Batch script file '{target}' not found.";
                        return result;
                    }
                    await ExecuteProcessAsync("cmd.exe", $"/c \"{target}\" {resolvedArgs}", config.TimeoutSeconds, result, cancellationToken);
                    break;

                case RenewalHookType.CustomExecutable:
                    await ExecuteProcessAsync(target, resolvedArgs, config.TimeoutSeconds, result, cancellationToken);
                    break;
            }
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.StandardError = $"Hook execution error: {ex.Message}";
        }
        finally
        {
            sw.Stop();
            result.DurationMs = sw.ElapsedMilliseconds;
        }

        return result;
    }

    private static async Task ExecuteProcessAsync(
        string fileName,
        string arguments,
        int timeoutSeconds,
        HookExecutionResult result,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var stdoutLock = new object();
        var stderrLock = new object();
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (stdoutLock) stdout.AppendLine(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (stderrLock) stderr.AppendLine(e.Data);
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(5, timeoutSeconds)));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
            process.WaitForExit();
            result.ExitCode = process.ExitCode;
            result.Success = process.ExitCode == 0;
            lock (stdoutLock) result.StandardOutput = stdout.ToString().Trim();
            lock (stderrLock) result.StandardError = stderr.ToString().Trim();
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            result.Success = false;
            result.StandardError = cancellationToken.IsCancellationRequested && !timeoutCts.IsCancellationRequested
                ? "Hook execution was canceled."
                : "Hook process timed out and was terminated.";
            result.ExitCode = -1;
        }
    }

    private static async Task ExecuteServiceRestartAsync(
        string serviceName,
        int timeoutSeconds,
        HookExecutionResult result,
        CancellationToken cancellationToken)
    {
        // Strict allowlist against command and argument injection
        if (string.IsNullOrWhiteSpace(serviceName) ||
            serviceName.Length > 256 ||
            !System.Text.RegularExpressions.Regex.IsMatch(serviceName, @"^[A-Za-z0-9._\- ]+$"))
        {
            result.Success = false;
            result.StandardError = "Invalid service name for Windows Service restart.";
            return;
        }

        int perStepTimeout = Math.Max(10, timeoutSeconds / 2);

        // Invoke net.exe directly without cmd.exe shell parsing
        var stopResult = new HookExecutionResult();
        await ExecuteProcessAsync("net.exe", $"stop \"{serviceName}\"", perStepTimeout, stopResult, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            result.Success = false;
            result.ExitCode = -1;
            result.StandardError = "Service restart was canceled.";
            return;
        }

        var startResult = new HookExecutionResult();
        await ExecuteProcessAsync("net.exe", $"start \"{serviceName}\"", perStepTimeout, startResult, cancellationToken);

        result.ExitCode = startResult.ExitCode;
        result.Success = startResult.Success;
        result.StandardOutput = string.Join(Environment.NewLine, new[] { stopResult.StandardOutput, startResult.StandardOutput }.Where(s => !string.IsNullOrWhiteSpace(s)));
        result.StandardError = string.Join(Environment.NewLine, new[] { stopResult.StandardError, startResult.StandardError }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }
}
