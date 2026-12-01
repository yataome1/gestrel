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

    public FontWeight LabelWeight => FontWeights.Normal;
}

public sealed record GestureOption(GestureDefinition Def)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public GestureCategory Category => BuiltInGestures.CategoryOf(Def);
}

/// <summary>
/// FR-14: compact topmost floating window for global Learning Mode.
/// Connects to the daemon's local named pipe so the user can draw anywhere on screen without
/// executing actions, watch animated stroke demos and practice built-in/custom gestures, or
/// record new custom gestures.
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
    private GestureOption? _practiceTarget;
    private string _activeFilter = "All";
    private bool _suppressSelectionPlay;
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

        UpdateFilterChipStyles();
        RefreshLocalizedText();
        RefreshGestureList(targetGesture);
        UpdateNewGestureState();

        if (initialStroke is not null)
            LoadInitialStroke(initialStroke);
        else if (!string.IsNullOrWhiteSpace(targetGesture))
            SelectTargetGesture(targetGesture);
        else
            EnterFreeDrawMode();

        _ = Task.Run(PipeLoopAsync);
    }

    public void LoadInitialStroke(double[] stroke)
    {
        ModeTabs.SelectedIndex = 0;
        EnterFreeDrawMode();
        HandleRecognizeStroke(stroke);
    }

    public void SelectTargetGesture(string gestureName)
    {
        ModeTabs.SelectedIndex = 0;
        _activeFilter = "All";
        PracticeSearchBox.Text = "";
        UpdateFilterChipStyles();
        RefreshGestureList(gestureName);

        if (PracticeGestureList.ItemsSource is IEnumerable<GestureOption> items)
        {
            var found = items.FirstOrDefault(i => string.Equals(i.Name, gestureName, StringComparison.Ordinal));
            if (found is not null)
            {
                _suppressSelectionPlay = true;
                PracticeGestureList.SelectedItem = found;
                PracticeGestureList.ScrollIntoView(found);
                _suppressSelectionPlay = false;
                StartPracticeTarget(found, autoPlay: true);
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        RecognizeCanvas.StopAnimation();
        CreateCanvas.StopAnimation();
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
        RefreshGestureList(_practiceTarget?.Name);
        UpdateTargetHeader();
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
        UpdateTargetHeader();
        if (_lastStroke is null && _practiceTarget is null)
            SetPracticeFeedback("neutral", Loc.T("S.Learn.NoStrokeYet"));
    }

    private void RefreshGestureList(string? preserveName)
    {
        var query = (PracticeSearchBox.Text ?? "").Trim();
        var items = BuiltInGestures.OrderForDisplay(_config.Gestures.Where(g => g.Kind == GestureKind.Stroke))
            .Select(g => new GestureOption(g))
            .Where(o => MatchesFilter(o) && (query.Length == 0 || o.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        _suppressSelectionPlay = true;
        PracticeGestureList.ItemsSource = items;
        if (!string.IsNullOrWhiteSpace(preserveName))
            PracticeGestureList.SelectedItem = items.FirstOrDefault(i => i.Name == preserveName);
        _suppressSelectionPlay = false;
    }

    private bool MatchesFilter(GestureOption option) => _activeFilter switch
    {
        "Direction" => option.Category == GestureCategory.Direction,
        "Bend" => option.Category == GestureCategory.Bend,
        "Symbol" => option.Category == GestureCategory.Symbol,
        "Custom" => option.Category == GestureCategory.Custom,
        _ => true,
    };

    private void UpdateFilterChipStyles()
    {
        var buttons = new[] { FilterAllBtn, FilterDirBtn, FilterBendBtn, FilterSymbolBtn, FilterCustomBtn };
        foreach (var btn in buttons)
        {
            var isSelected = string.Equals(btn.Tag as string, _activeFilter, StringComparison.Ordinal);
            btn.SetResourceReference(StyleProperty, isSelected ? "PrimaryButton" : "SecondaryButton");
        }
    }

    private void FilterChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string filter }) return;
        _activeFilter = filter;
        UpdateFilterChipStyles();
        RefreshGestureList(_practiceTarget?.Name);
    }

    private void PracticeSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PracticeSearchPlaceholder.Visibility = PracticeSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshGestureList(_practiceTarget?.Name);
    }

    private void PracticeGestureList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionPlay) return;
        if (PracticeGestureList.SelectedItem is GestureOption option)
            StartPracticeTarget(option, autoPlay: true);
    }

    private void PlayGesture_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not GestureOption option) return;
        _suppressSelectionPlay = true;
        PracticeGestureList.SelectedItem = option;
        _suppressSelectionPlay = false;
        StartPracticeTarget(option, autoPlay: true);
        e.Handled = true;
    }

    private void Replay_Click(object sender, RoutedEventArgs e)
    {
        if (_practiceTarget is not null)
            StartPracticeTarget(_practiceTarget, autoPlay: true);
    }

    private void FreeDraw_Click(object sender, RoutedEventArgs e) => EnterFreeDrawMode();

    private void EnterFreeDrawMode()
    {
        _practiceTarget = null;
        _lastStroke = null;
        _suppressSelectionPlay = true;
        PracticeGestureList.SelectedItem = null;
        _suppressSelectionPlay = false;
        RecognizeCanvas.SetReference(null);
        RecognizeCanvas.Clear();
        CandidateList.ItemsSource = null;
        CreateFromStrokeButton.IsEnabled = false;
        UpdateTargetHeader();
        SetPracticeFeedback("neutral", Loc.T("S.Learn.NoStrokeYet"));
    }

    private void StartPracticeTarget(GestureOption target, bool autoPlay)
    {
        _practiceTarget = target;
        UpdateTargetHeader();
        RecognizeCanvas.SetReference(target.FirstSample);
        if (autoPlay && target.FirstSample is not null)
        {
            SetPracticeFeedback("neutral", Loc.T("S.Learn.PlayingStatus", target.Name));
            var targetName = target.Name;
            RecognizeCanvas.PlayAnimation(target.FirstSample, () =>
            {
                if (_practiceTarget?.Name == targetName)
                    SetPracticeFeedback("neutral", Loc.T("S.Learn.PlayedStatus", targetName));
            });
        }
    }

    private void UpdateTargetHeader()
    {
        TargetNameText.Text = _practiceTarget is not null
            ? _practiceTarget.Name
            : Loc.T("S.Learn.TargetFree");
        ReplayButton.IsEnabled = _practiceTarget?.FirstSample is not null;
    }

    private void SetPracticeFeedback(string kind, string text)
    {
        PracticeFeedbackText.Text = text;
        switch (kind)
        {
            case "hit":
                PracticeFeedbackBorder.SetResourceReference(Border.BorderBrushProperty, "GestrelSuccessBrush");
                PracticeFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelSuccessBrush");
                break;
            case "warn":
                PracticeFeedbackBorder.SetResourceReference(Border.BorderBrushProperty, "GestrelWarningBrush");
                PracticeFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelWarningBrush");
                break;
            default:
                PracticeFeedbackBorder.SetResourceReference(Border.BorderBrushProperty, "GestrelBorderBrush");
                PracticeFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelTextBrush");
                break;
        }
    }

    private async Task PipeLoopAsync()
    {
        var retryDelayMs = 1200;
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeClientStream? client = null;
            var wasConnected = false;
            try
            {
                client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await client.ConnectAsync(1500, _cts.Token).ConfigureAwait(false);
                wasConnected = true;
                retryDelayMs = 1200;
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
                // Daemon not running or pipe disconnected; fall back to local canvas and retry with backoff.
            }
            finally
            {
                lock (_pipeLock)
                {
                    if (ReferenceEquals(_pipe, client)) _pipe = null;
                }

                client?.Dispose();
                if (wasConnected && !_cts.IsCancellationRequested)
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
                await Task.Delay(retryDelayMs, _cts.Token).ConfigureAwait(false);
                retryDelayMs = Math.Min(retryDelayMs * 2, 10_000);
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

        if (_practiceTarget is not null)
        {
            if (match.Accepted && string.Equals(match.Name, _practiceTarget.Name, StringComparison.Ordinal))
                SetPracticeFeedback("hit", Loc.T("S.Learn.PracticeHit", match.Name!, match.Score));
            else if (match.Accepted)
                SetPracticeFeedback("warn", Loc.T("S.Learn.PracticeMiss", match.Name!, match.Score, _practiceTarget.Name));
            else if (list.Count > 0)
                SetPracticeFeedback("warn", Loc.T("S.Learn.PracticeUnrecognized", list[0].Name, list[0].Score));
            else
                SetPracticeFeedback("warn", Loc.T("S.Learn.NotRecognized"));
        }
        else
        {
            if (match.Accepted)
                SetPracticeFeedback("hit", Loc.T("S.Learn.FreeMatch", match.Name!, match.Score));
            else if (list.Count > 0)
                SetPracticeFeedback("warn", Loc.T("S.Learn.PracticeUnrecognized", list[0].Name, list[0].Score));
            else
                SetPracticeFeedback("warn", Loc.T("S.Learn.NotRecognized"));
        }

        CreateFromStrokeButton.IsEnabled = true;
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
        RefreshGestureList(_practiceTarget?.Name);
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
