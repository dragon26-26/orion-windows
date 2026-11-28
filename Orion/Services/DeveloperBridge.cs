using Microsoft.UI.Dispatching;
using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Orion
{
    /// &lt;summary&gt;
    /// Explicit, local-only developer bridge. Disabled unless App starts it
    /// with --dev-bridge. One pipe is exposed per profile process and access
    /// is restricted to the current Windows user.
    /// &lt;/summary&gt;
    internal static class DeveloperBridge
    {
        private const string ProtocolName = "orion-dev-bridge-v1";
        private static readonly object Sync = new();

        private static CancellationTokenSource? _cts;
        private static Task? _loop;
        private static DispatcherQueue? _dispatcher;
        private static long _profileId;
        private static string? _pipeName;

        public static void Start(long profileId, DispatcherQueue dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);

            lock (Sync)
            {
                if (_cts != null)
                    return;

                _profileId = profileId;
                _dispatcher = dispatcher;
                _pipeName = $"Orion.DevBridge.Profile.{profileId}";
                _cts = new CancellationTokenSource();

                string pipeName = _pipeName;
                CancellationToken token = _cts.Token;
                _loop = Task.Run(() => RunAsync(pipeName, token), token);
            }

            OrionBackend.LogInfo($"DeveloperBridge: started {_pipeName}");
        }

        public static void Stop()
        {
            CancellationTokenSource? cts;

            lock (Sync)
            {
                cts = _cts;
                if (cts == null)
                    return;

                _cts = null;
                _loop = null;
                _dispatcher = null;
                _pipeName = null;
            }

            try
            {
                cts.Cancel();
            }
            finally
            {
                cts.Dispose();
            }

            OrionBackend.LogInfo("DeveloperBridge: stopped");
        }

        private static async Task RunAsync(string pipeName, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(
                        pipeName,
                        PipeDirection.InOut,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);

                    using var reader = new StreamReader(
                        pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false,
                        bufferSize: 4096, leaveOpen: true);
                    using var writer = new StreamWriter(
                        pipe, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true)
                    {
                        AutoFlush = true
                    };

                    await writer.WriteLineAsync(JsonSerializer.Serialize(new
                    {
                        protocol = ProtocolName,
                        profileId = _profileId
                    })).ConfigureAwait(false);

                    while (!token.IsCancellationRequested && pipe.IsConnected)
                    {
                        string? line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                        if (line == null)
                            break;

                        string response = await HandleCommandAsync(line.Trim(), token)
                            .ConfigureAwait(false);
                        await writer.WriteLineAsync(response).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (IOException ex)
                {
                    OrionBackend.LogWarning($"DeveloperBridge: pipe error: {ex.Message}");
                }
                catch (Exception ex)
                {
                    OrionBackend.LogWarning($"DeveloperBridge: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static async Task&lt;string&gt; HandleCommandAsync(string command, CancellationToken token)
        {
            if (string.Equals(command, "ping", StringComparison.OrdinalIgnoreCase))
            {
                return JsonSerializer.Serialize(new { ok = true, result = "pong" });
            }

            if (string.Equals(command, "help", StringComparison.OrdinalIgnoreCase))
            {
                return JsonSerializer.Serialize(new
                {
                    ok = true,
                    protocol = ProtocolName,
                    commands = new[] { "ping", "help", "status", "profile" }
                });
            }

            if (string.Equals(command, "status", StringComparison.OrdinalIgnoreCase))
            {
                object status = await OnUiThreadAsync(() =&gt; new
                {
                    ok = true,
                    pid = Environment.ProcessId,
                    profileId = _profileId,
                    engine = OrionBackend.IsBlinkEngine ? "blink" : "webkit",
                    windowCount = MainWindow.AllWindows.Count,
                    running = _cts != null
                }, token).ConfigureAwait(false);

                return JsonSerializer.Serialize(status);
            }

            if (string.Equals(command, "profile", StringComparison.OrdinalIgnoreCase))
            {
                object profile = await OnUiThreadAsync(() =&gt;
                {
                    Profile? current = OrionBackend.GetProfiles()
                        .FirstOrDefault(p =&gt; p.Id == _profileId);

                    return current == null
                        ? (object)new { ok = false, error = "Current profile not found" }
                        : new
                        {
                            ok = true,
                            id = current.Id,
                            name = current.Name,
                            engine = current.Engine
                        };
                }, token).ConfigureAwait(false);

                return JsonSerializer.Serialize(profile);
            }

            return JsonSerializer.Serialize(new
            {
 ok = false,
 error = $"Unknown command: {command}",
 commands = new[] { "ping", "help", "status", "profile" }
            });
        }

        private static async Task&lt;T&gt; OnUiThreadAsync&lt;T&gt;(Func&lt;T&gt; action, CancellationToken token)
        {
            DispatcherQueue dispatcher = _dispatcher
 ?? throw new InvalidOperationException("DeveloperBridge is not running.");

            if (dispatcher.HasThreadAccess)
                return action();

            var tcs = new TaskCompletionSource&lt;T&gt;(
                TaskCreationOptions.RunContinuationsAsynchronously);

            if (!dispatcher.TryEnqueue(() =&gt;
            {
                try
                {
                    tcs.TrySetResult(action());
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }))
            {
                throw new InvalidOperationException("DeveloperBridge dispatcher is unavailable.");
            }

            using CancellationTokenRegistration registration =
                token.Register(() =&gt; tcs.TrySetCanceled(token));

            return await tcs.Task.ConfigureAwait(false);
        }
    }
}
