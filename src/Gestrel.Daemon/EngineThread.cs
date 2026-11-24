using Gestrel.Core.Diagnostics;
using Gestrel.Core.Engine;
using Gestrel.Core.Input;
using Gestrel.Platform.Windows;
using Gestrel.Platform.Windows.Overlay;

namespace Gestrel.Daemon;

/// <summary>
/// The engine thread: drains the hook queue, runs <see cref="GestureEngine"/>, and owns the
/// overlay windows (so it also pumps messages). Sleeps on a kernel event when idle (NFR-05).
/// </summary>
internal sealed class EngineThread : IDisposable
{
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Func<OverlayRenderer, GestureEngine> _engineFactory;
    private volatile bool _stop;

    public EngineThread(Func<OverlayRenderer, GestureEngine> engineFactory)
    {
        _engineFactory = engineFactory;
        Sink = new RingBufferSink(8192, () => _wake.Set());
        _thread = new Thread(Run) { IsBackground = true, Name = "Gestrel engine", Priority = ThreadPriority.AboveNormal };
    }

    public RingBufferSink Sink { get; }

    public GestureEngine Engine { get; private set; } = null!;

    public OverlayRenderer Overlay { get; private set; } = null!;

    public void Start()
    {
        _thread.Start();
        _ready.Wait();
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread.Join(2000);
        _wake.Dispose();
    }

    private void Run()
    {
        Overlay = new OverlayRenderer();
        Engine = _engineFactory(Overlay);
        _ready.Set();
        var handle = _wake.SafeWaitHandle.DangerousGetHandle();
        while (!_stop)
        {
            // While drawing, wake at least every 16 ms so the trail is flushed; otherwise sleep.
            SystemInput.WaitAndPump(handle, Engine.IsDrawing ? 16 : -1);
            try
            {
                while (Sink.Queue.TryDequeue(out var e)) Engine.Handle(e);
                Engine.CheckCancelKey();
                Overlay.Flush();
            }
            catch (Exception ex)
            {
                Log.Error("engine loop failed", ex);
            }

            SystemInput.PumpPending();
        }

        Overlay.Dispose();
    }
}
