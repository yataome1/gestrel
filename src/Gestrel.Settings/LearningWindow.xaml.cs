using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Localization;
using Gestrel.Core.Recognition;

namespace Gestrel.Settings;

public sealed record LearnCandidateItem(string Name, double Score, double[]? Sample, bool IsTopAccepted)
{
    public string ScoreText => $"{Score:P0}";

    public FontWeight LabelWeight => IsTopAccepted ? FontWeights.SemiBold : FontWeights.Normal;
}

public sealed record GestureOption(GestureDefinition Def)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();
}

/// <summary>
/// FR-14: compact topmost floating window for global Learning Mode.
/// Connects to the daemon's local named pipe so the user can draw anywhere on screen without
/// executing actions, inspect Top-3 matched gestures, reinforce existing gestures, or create new ones.
/// </summary>
public partial class LearningWindow : Window
{
    private readonly GestrelConfig _config;
    private readonly string _pipeName;
    private readonly Action<string?> _onConfigMutated;
    private readonly List<double[]> _newSamples = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly object _pipeLock = new();
    private NamedPipeClientStream? _pipe;
    private double[]? _lastStroke;
    private bool _pipeConnected;

    public LearningWindow(
        GestrelConfig config,
        bool isDev,
        Action<string?> onConfigMutated,
        double[]? initialStroke = null,
        string? targetGesture = null)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);
        _config = config;
        _pipeName = isDev ? "Gestrel.Learn.Dev" : "Gestrel.Learn";
        _onConfigMutated = onConfigMutated;

        RecognizeCanvas.StrokeCompleted += OnLocalRecognizeStroke;
        CreateCanvas.StrokeCompleted += OnLocalCreateStroke;
        Loc.Changed += OnLanguageChanged;

        RefreshLocalizedText();
        RefreshGestureList(targetGesture);
        UpdateNewGestureState();

        if (initialStroke is not null)
            LoadInitialStroke(initialStroke);

        _ = Task.Run(PipeLoopAsync);
    }

    public void LoadInitialStroke(double[] stroke)
    {
        ModeTabs.SelectedIndex = 0;
        HandleRecognizeStroke(stroke);
    }

    public void SelectTargetGesture(string gestureName)
    {
        ModeTabs.SelectedIndex = 0;
        RefreshGestureList(gestureName);
        UpdateReinforceButtons();
    }

    protected override void OnClosed(EventArgs e)
    {
        Loc.Changed -= OnLanguageChanged;
        _cts.Cancel();
        lock (_pipeLock)
        {
            try
            {
                _pipe?.Dispose();
            }
            catch
            {
            }

            _pipe = null;
        }

        _cts.Dispose();
        base.OnClosed(e);
    }

    private void OnLanguageChanged() => Dispatcher.BeginInvoke(() =>
    {
        RefreshLocalizedText();
        RefreshGestureList((ReinforceTarget.SelectedItem as GestureOption)?.Name);
        UpdateNewGestureState();
    });

    private void RefreshLocalizedText()
    {
        var triggerLabel = Loc.T("Button." + _config.Settings.Trigger.Button);
        BannerText.Text = _pipeConnected
            ? Loc.T("S.Learn.ActiveBanner", triggerLabel)
            : Loc.T("S.Learn.OfflineBanner");
        if (_pipeConnected)
            StatusBanner.BorderBrush = SystemColors.AccentColorBrush;
        else
            StatusBanner.SetResourceReference(Border.BorderBrushProperty, "GestrelWarningBrush");
        RecognizeCanvas.Placeholder = Loc.T("S.Learn.CanvasHint");
        CreateCanvas.Placeholder = Loc.T("S.Learn.CanvasHint");
        if (_lastStroke is null) MatchSummary.Text = Loc.T("S.Learn.NoStrokeYet");
    }

    private void RefreshGestureList(string? selectName)
    {
        var items = BuiltInGestures.OrderForDisplay(_config.Gestures.Where(g => g.Kind == GestureKind.Stroke))
            .Select(g => new GestureOption(g))
            .ToList();
        ReinforceTarget.ItemsSource = items;
        ReinforceTarget.SelectedItem = items.FirstOrDefault(i => i.Name == selectName) ?? items.FirstOrDefault();
    }

    private async Task PipeLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeClientStream? client = null;
            try
            {
                client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await client.ConnectAsync(1500, _cts.Token).ConfigureAwait(false);
                lock (_pipeLock) _pipe = client;
                await Dispatcher.InvokeAsync(() =>
                {
                    _pipeConnected = true;
                    RefreshLocalizedText();
                });

                using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                while (!_cts.IsCancellationRequested && client.IsConnected)
                {
                    var line = await reader.ReadLineAsync(_cts.Token).ConfigureAwait(false);
                    if (line is null) break;
                    var msg = ConfigSerializer.DeserializeLearnMessage(line);
                    if (msg is { Stroke.Length: >= 4 })
                        _ = Dispatcher.BeginInvoke(() => OnPipeStroke(msg));
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Daemon not running or pipe disconnected; fall back to local canvas and retry.
            }
            finally
            {
                lock (_pipeLock)
                {
                    if (ReferenceEquals(_pipe, client)) _pipe = null;
                }

                client?.Dispose();
                if (!_cts.IsCancellationRequested)
                {
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        _pipeConnected = false;
                        RefreshLocalizedText();
                    });
                }
            }

            try
            {
                await Task.Delay(1200, _cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void OnPipeStroke(LearnStrokeMessage msg)
    {
        if (ModeTabs.SelectedIndex == 0)
            HandleRecognizeStroke(msg.Stroke);
        else
            AddNewSample(msg.Stroke);
    }

    private void OnLocalRecognizeStroke(IReadOnlyList<Point2> pts)
    {
        var normalized = StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(pts));
        HandleRecognizeStroke(normalized);
    }

    private void OnLocalCreateStroke(IReadOnlyList<Point2> pts)
    {
        var normalized = StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(pts));
        AddNewSample(normalized);
    }

    private void HandleRecognizeStroke(double[] normalized)
    {
        _lastStroke = normalized;
        RecognizeCanvas.Show(normalized);

        var recognizer = BuildRecognizer();
        var pts = StrokeMath.FromFlat(normalized);
        var match = recognizer.Recognize(pts);
        var candidates = recognizer.TopCandidates(pts, 3);

        var byName = _config.Gestures.ToDictionary(g => g.Name, g => g.Samples.FirstOrDefault(), StringComparer.Ordinal);
        var list = candidates.Select((c, i) =>
            new LearnCandidateItem(c.Name, c.Score, byName.GetValueOrDefault(c.Name), i == 0 && match.Accepted)).ToList();

        CandidateList.ItemsSource = list;
        MatchSummary.Text = match.Accepted
            ? $"{match.Name} ({match.Score:P0})"
            : Loc.T("S.Learn.NotRecognized");

        if (list.Count > 0)
        {
            CandidateList.SelectedIndex = 0;
            SelectReinforceTarget(list[0].Name);
        }

        UpdateReinforceButtons();
    }

    private void SelectReinforceTarget(string name)
    {
        if (ReinforceTarget.ItemsSource is IEnumerable<GestureOption> items)
            ReinforceTarget.SelectedItem = items.FirstOrDefault(i => i.Name == name);
    }

    private void CandidateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CandidateList.SelectedItem is LearnCandidateItem item)
            SelectReinforceTarget(item.Name);
    }

    private void ReinforceTarget_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateReinforceButtons();

    private void UpdateReinforceButtons()
    {
        ReinforceButton.IsEnabled = _lastStroke is not null && ReinforceTarget.SelectedItem is GestureOption;
        CreateFromStrokeButton.IsEnabled = _lastStroke is not null;
    }

    private void Reinforce_Click(object sender, RoutedEventArgs e)
    {
        if (_lastStroke is null || ReinforceTarget.SelectedItem is not GestureOption target) return;
        target.Def.Samples.Add((double[])_lastStroke.Clone());
        _onConfigMutated(target.Name);
        RefreshGestureList(target.Name);
        FeedbackText.Text = Loc.T("S.Learn.Reinforced", target.Name, target.Def.Samples.Count);
        HandleRecognizeStroke(_lastStroke);
    }

    private void CreateFromStroke_Click(object sender, RoutedEventArgs e)
    {
        if (_lastStroke is null) return;
        _newSamples.Clear();
        AddNewSample(_lastStroke);
        ModeTabs.SelectedIndex = 1;
        NewNameBox.Focus();
    }

    private void AddNewSample(double[] normalized)
    {
        _newSamples.Add(normalized);
        CreateCanvas.Show(normalized);
        UpdateNewGestureState();
    }

    private void RemoveNewSample_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not double[] sample) return;
        _newSamples.Remove(sample);
        if (_newSamples.Count > 0) CreateCanvas.Show(_newSamples[^1]);
        else CreateCanvas.Clear();
        UpdateNewGestureState();
    }

    private void ClearNew_Click(object sender, RoutedEventArgs e)
    {
        _newSamples.Clear();
        CreateCanvas.Clear();
        UpdateNewGestureState();
    }

    private void NewNameBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateCreateButton();

    private void UpdateNewGestureState()
    {
        NewSamplesList.ItemsSource = _newSamples.ToList();
        NewHintText.Text = Loc.T("S.Learn.NewHint", _newSamples.Count);

        if (_newSamples.Count == 0)
        {
            NewConflictText.Text = "";
        }
        else
        {
            var conflicts = GestureConflicts.Find(_newSamples.Select(StrokeMath.FromFlat), BuildRecognizer());
            if (conflicts.Count > 0)
            {
                NewConflictText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelWarningBrush");
                NewConflictText.Text = Loc.T("S.Learn.Conflict", conflicts[0].OtherGesture, conflicts[0].Similarity);
            }
            else
            {
                NewConflictText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelSuccessBrush");
                NewConflictText.Text = Loc.T("S.Learn.NoConflict");
            }
        }

        UpdateCreateButton();
    }

    private void UpdateCreateButton()
    {
        var name = NewNameBox.Text.Trim();
        var validName = name.Length > 0 && !_config.Gestures.Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
        CreateButton.IsEnabled = _newSamples.Count >= 3 && validName;
    }

    private void CreateGesture_Click(object sender, RoutedEventArgs e)
    {
        var name = NewNameBox.Text.Trim();
        if (name.Length == 0 || _config.Gestures.Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            FeedbackText.Text = Loc.T("S.Gestures.NameTaken");
            return;
        }

        if (_newSamples.Count < 3) return;

        _config.Gestures.Add(new GestureDefinition { Name = name, BuiltIn = false, Samples = _newSamples.ToList() });
        _newSamples.Clear();
        NewNameBox.Text = "";
        CreateCanvas.Clear();
        _onConfigMutated(name);
        RefreshGestureList(name);
        UpdateNewGestureState();
        FeedbackText.Text = Loc.T("S.Learn.Created", name);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private Recognizer BuildRecognizer() => Recognizer.FromSamples(
        _config.Gestures
            .Where(g => g.Kind == GestureKind.Stroke && g.Samples.Count > 0)
            .Select(g => (g.Name, g.Samples.Select(s => (IReadOnlyList<Point2>)StrokeMath.FromFlat(s)))),
        new RecognizerOptions
        {
            MinScore = _config.Settings.Recognition.MinScore,
            RotationToleranceDegrees = _config.Settings.Recognition.RotationToleranceDegrees,
        });
}
