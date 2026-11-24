using System.IO.Pipes;
using System.Text;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Recognition;

namespace Gestrel.Daemon;

/// <summary>
/// FR-14: local-only named pipe server for global Learning Mode.
/// While Settings holds a connection open, the daemon captures gestures drawn anywhere on screen
/// without executing actions and streams each normalized stroke + Top-3 matches over the pipe.
/// Closing the learning window (or crashing) disconnects the pipe and automatically exits learning mode.
/// </summary>
internal sealed class LearningBridge : IDisposable
{
    private readonly string _pipeName;
    private readonly Action<bool> _onStateChanged;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _writeLock = new();
    private readonly Thread _thread;
    private NamedPipeServerStream? _active;

    public LearningBridge(string pipeName, Action<bool> onStateChanged)
    {
        _pipeName = pipeName;
        _onStateChanged = onStateChanged;
        _thread = new Thread(Run) { IsBackground = true, Name = "Gestrel learning pipe" };
    }

    public void Start() => _thread.Start();

    public void Send(LearnStrokeMessage msg)
    {
        var line = ConfigSerializer.SerializeLearnMessage(msg) + "\n";
        var bytes = Encoding.UTF8.GetBytes(line);
        lock (_writeLock)
        {
            var pipe = _active;
            if (pipe is null || !pipe.IsConnected) return;
            try
            {
                pipe.Write(bytes, 0, bytes.Length);
                pipe.Flush();
            }
            catch (IOException)
            {
                // Client disconnected; the reader loop will tear down learning mode.
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        lock (_writeLock)
        {
            try
            {
                _active?.Dispose();
            }
            catch
            {
            }

            _active = null;
        }

        _thread.Join(1000);
        _cts.Dispose();
    }

    private void Run()
    {
        var buf = new byte[16];
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                server.WaitForConnectionAsync(_cts.Token).GetAwaiter().GetResult();

                lock (_writeLock) _active = server;
                Log.Info("learning mode entered");
                _onStateChanged(true);

                // Block until the client closes the pipe or exits unexpectedly.
                while (!_cts.IsCancellationRequested && server.IsConnected)
                {
                    var n = server.ReadAsync(buf, _cts.Token).AsTask().GetAwaiter().GetResult();
                    if (n == 0) break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // Normal disconnect or pipe reset.
            }
            catch (Exception ex)
            {
                Log.Warn("learning pipe error", ex);
                Thread.Sleep(250);
            }
            finally
            {
                var wasActive = false;
                lock (_writeLock)
                {
                    if (ReferenceEquals(_active, server))
                    {
                        _active = null;
                        wasActive = true;
                    }
                }

                if (wasActive)
                {
                    Log.Info("learning mode exited");
                    _onStateChanged(false);
                }

                server?.Dispose();
            }
        }
    }
}
