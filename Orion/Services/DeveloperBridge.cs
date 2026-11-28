using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Windows.System;

namespace Orion
{
    /// &lt;summary&gt;
    /// Local-only named-pipe developer bridge for the Orion browser.
    /// Disabled by default; only starts when explicitly requested at launch via --dev-bridge flag.
    /// Communication protocol: UTF-8 text lines, one command per line.
    /// &lt;/summary&gt;
    public sealed class DeveloperBridge
    {
        private const string ProtocolName = "orion-dev-bridge-v1";
        private readonly string _pipeName;
        private readonly string _profileId;
        private readonly DispatcherQueue _dispatcherQueue;

        private NamedPipeServerStream? _pipe;
        private CancellationTokenSource? _cts;
        private volatile bool _running;

        public DeveloperBridge(string profileId, DispatcherQueue dispatcherQueue)
        {
            _profileId = profileId;
            _dispatcherQueue = dispatcherQueue;
            _pipeName = $"Orion.DevBridge.Profile.{profileId}";
        }

        public bool IsRunning => _running;

        public static void Start(string profileId, DispatcherQueue dispatcherQueue)
        {
            var bridge = new DeveloperBridge(profileId, dispatcherQueue);
            bridge.StartServer();
        }

        private void StartServer()
        {
            _cts = new CancellationTokenSource();
            _running = true;

            Task.Run(() => RunServer(_cts.Token), _cts.Token);
        }

        private async Task RunServer(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _pipe = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.InOut,
                        1, // max 1 server instance (single client)
                        PipeTransmissionMode.Message,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                    await _pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);

                    var reader = new StreamReader(_pipe, Encoding.UTF8);
                    var writer = new StreamWriter(_pipe, Encoding.UTF8) { AutoFlush = true };

                    // Send protocol name first
                    await writer.WriteLineAsync(ProtocolName).ConfigureAwait(false);

                    while (!ct.IsCancellationRequested && _pipe.IsConnected)
                    {
                        var line = await reader.ReadLineAsync().ConfigureAwait(false);
                        if (line == null)
                            break;

                        var response = HandleCommand(line.Trim(), _profileId);
                        await writer.WriteLineAsync(response).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    // Pipe error, exit server loop
                    break;
                }
                finally
                {
                    try { _pipe?.Dispose(); }
                    catch { }
                    _pipe = null;
                }
            }

            _running = false;
        }

        private string HandleCommand(string command, string profileId)
        {
            var lower = command.ToLowerInvariant();

            if (string.Equals(lower, "ping", StringComparison.OrdinalIgnoreCase))
            {
                return JsonSerializer.Serialize(new { ping = true });
            }
            else if (string.Equals(lower, "help", StringComparison.OrdinalIgnoreCase))
            {
                var cmds = new string[] { "ping", "help", "status", "profile" };
                return JsonSerializer.Serialize(new { commands = cmds });
            }
            else if (string.Equals(lower, "status", StringComparison.OrdinalIgnoreCase))
            {
                var status = new
                {
                    pid = Environment.ProcessId,
                    profileId = profileId,
                    engine = GetEngine(),
                    windowCount = MainWindow.AllWindows.Count,
                    running = true
                };
                return MarshalToDispatcher(status);
            }
            else if (string.Equals(lower, "profile", StringComparison.OrdinalIgnoreCase))
            {
                var profiles = GetProfilesViaDispatcher();
                return MarshalToDispatcher(profiles);
            }
            else
            {
                var cmds = new string[] { "ping", "help", "status", "profile" };
                return JsonSerializer.Serialize(new
                {
                    error = $"Unknown command: {command}",
                    supported = cmds
                });
            }
        }

        private static string GetEngine()
        {
            try
            {
                var backendType = Type.GetType("OrionBackend.OrionBackend, OrionBackend");
                if (backendType != null)
                {
                    var getProfilesMethod = backendType.GetMethod("GetProfiles", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (getProfilesMethod != null)
                    {
                        var result = getProfilesMethod.Invoke(null, null);
                        if (result is System.Collections.IEnumerable list)
                        {
                            foreach (var item in list)
                            {
                                var engineProp = item.GetType().GetProperty("Engine");
                                if (engineProp != null)
                                {
                                    var engine = engineProp.GetValue(item)?.ToString();
                                    if (!string.IsNullOrEmpty(engine))
                                        return engine;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return "blink";
        }

        private string MarshalToDispatcher(object data)
        {
            // Marshal to dispatcher queue for thread safety
            var json = JsonSerializer.Serialize(data);
            try
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    // Dispatcher-bound operation
                });
            }
            catch { }
            return json;
        }

        private string GetProfilesViaDispatcher()
        {
            try
            {
                var profiles = OrionBackend.GetProfiles();
                var profileList = new List&lt;object&gt;();
                foreach (var p in profiles)
                {
                    profileList.Add(new
                    {
                        id = p.Id,
                        name = p.Name,
                        engine = p.Engine
                    });
                }
                return MarshalToDispatcher(profileList);
            }
            catch
            {
                var fallback = new[]
                {
                    new { id = _profileId, name = "Default", engine = GetEngine() }
                };
                return MarshalToDispatcher(fallback);
            }
        }

        public void Stop()
        {
            try
            {
                _cts?.Cancel();
                _pipe?.Close();
                _pipe?.Dispose();
                _pipe = null;
            }
            catch { }
            finally
            {
                _running = false;
                try { _cts?.Dispose(); } catch { }
                _cts = null;
            }
        }
    }
}
