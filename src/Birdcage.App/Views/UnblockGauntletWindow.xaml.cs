using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Birdcage.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;

namespace Birdcage.App.Views;

public partial class UnblockGauntletWindow : Window
{
    private const double HoldTargetSeconds = 15.0;

    private readonly AppController _controller;
    private readonly DispatcherTimer _secondTimer;
    private readonly DispatcherTimer _holdTimer;

    private int _stage = 1;
    private bool _isWindowActive = true;

    // Stage 1
    private readonly string _stage1Roast = Roasts.RandomFrom(Roasts.Stage1Roasts);
    private int? _selectedExcuseIndex;
    private int _stage1Remaining = 10;

    // Stage 2
    private readonly string _targetConfession = Roasts.RandomFrom(Roasts.Confessions);
    private int _pasteAttempts;

    // Stage 3
    private int _dodgeClicks;
    private int _dodgesLeftForTarget = 2;
    private double _targetX = 220;
    private double _targetY = 100;

    // Stage 4
    private int _mathSolved;
    private MathChallenge _currentMath = MathChallenge.Generate();

    // Stage 5
    private bool _isHolding;
    private double _holdElapsed;
    private bool _holdCompleted;

    public UnblockGauntletWindow(AppController controller)
    {
        InitializeComponent();
        _controller = controller;

        SourceInitialized += (_, _) => NativeMethods.ApplyWindows11DarkWindowChrome(this, roundedCorners: true);
        Activated += (_, _) =>
        {
            _isWindowActive = true;
            UpdateStage1TimerUI();
        };
        Deactivated += (_, _) =>
        {
            _isWindowActive = false;
            if (_isHolding)
            {
                _isHolding = false;
                HoldBarContainer.ReleaseMouseCapture();
            }

            UpdateStage1TimerUI();
        };

        ConfessionInput.PasteAttempted += OnConfessionPasteAttempted;

        _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _secondTimer.Tick += OnSecondTimerTick;
        _secondTimer.Start();

        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _holdTimer.Tick += OnHoldTimerTick;
        _holdTimer.Start();

        Closed += (_, _) =>
        {
            _secondTimer.Stop();
            _holdTimer.Stop();
        };

        InitializeStage1();
        RenderStage();
    }

    private void RenderStage()
    {
        Stage1Panel.Visibility = _stage == 1 ? Visibility.Visible : Visibility.Collapsed;
        Stage2Panel.Visibility = _stage == 2 ? Visibility.Visible : Visibility.Collapsed;
        Stage3Panel.Visibility = _stage == 3 ? Visibility.Visible : Visibility.Collapsed;
        Stage4Panel.Visibility = _stage == 4 ? Visibility.Visible : Visibility.Collapsed;
        Stage5Panel.Visibility = _stage == 5 ? Visibility.Visible : Visibility.Collapsed;

        StageTitleText.Text = _stage switch
        {
            1 => "Step 1 of 5: Confront Your Goals",
            2 => "Step 2 of 5: Type Your Confession",
            3 => "Step 3 of 5: Chase Your Dignity",
            4 => "Step 4 of 5: Wake Up Your Prefrontal Cortex",
            _ => "Step 5 of 5: The 15-Second Hold of Shame",
        };

        RebuildStepIndicators();

        switch (_stage)
        {
            case 2:
                RenderConfessionHighlight();
                ConfessionInput.Focus();
                break;
            case 3:
                UpdateDodgeUI();
                MoveTargetRandomly(animate: false);
                break;
            case 4:
                RenderMathUI();
                MathAnswerInput.Focus();
                break;
            case 5:
                InitializeStage5();
                break;
        }
    }

    private void RebuildStepIndicators()
    {
        StepIndicatorPanel.Children.Clear();
        var redBrush = (Brush)FindResource("RedAccentBrush");
        var inactiveBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

        for (var step = 1; step <= 5; step++)
        {
            StepIndicatorPanel.Children.Add(new Border
            {
                Width = step == _stage ? 26 : 14,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(3, 0, 3, 0),
                Background = step <= _stage ? redBrush : inactiveBrush,
            });
        }
    }

    // =========================================================================
    // STAGE 1: Confront Your Goals
    // =========================================================================

    private void InitializeStage1()
    {
        Stage1RoastText.Text = _stage1Roast;
        var lasted = DurationFormatter.Short(_controller.Store.CurrentSessionDurationSeconds(_controller.Now));
        var peeks = _controller.Store.TodayStats.PeeksBlocked;
        Stage1StatsText.Text = $"You lasted {lasted}. Caught peeking today: {peeks} {(peeks == 1 ? "time" : "times")}.";

        Stage1GoalsPanel.Children.Clear();
        var unfinished = _controller.Store.UnfinishedGoals;
        if (unfinished.Count == 0)
        {
            Stage1GoalsPanel.Children.Add(new TextBlock
            {
                Text = "You didn't even write down any goals yet, and you're already trying to open X. Bold strategy.",
                FontSize = 12.5,
                FontStyle = FontStyles.Italic,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
            });
        }
        else
        {
            var greenBrush = (Brush)FindResource("GreenAccentBrush");
            foreach (var goal in unfinished.Take(4))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock
                {
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    Text = "\uE72A",
                    FontSize = 11,
                    Foreground = greenBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0),
                });
                row.Children.Add(new TextBlock
                {
                    Text = goal.Text,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("TextPrimaryBrush"),
                });
                Stage1GoalsPanel.Children.Add(row);
            }
        }

        RebuildExcusesList();
        UpdateStage1TimerUI();
    }

    private void RebuildExcusesList()
    {
        ExcusesPanel.Children.Clear();
        var redBrush = (Brush)FindResource("RedAccentBrush");
        var redTint = (Brush)FindResource("RedTintBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");
        var textSecondary = (Brush)FindResource("TextSecondaryBrush");

        for (var i = 0; i < Roasts.Excuses.Count; i++)
        {
            var idx = i;
            var isSelected = _selectedExcuseIndex == idx;

            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
                Background = isSelected ? redTint : new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)),
                BorderBrush = isSelected ? (Brush)FindResource("RedBorderBrush") : Brushes.Transparent,
                BorderThickness = new Thickness(1),
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var radioIcon = new TextBlock
            {
                FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                Text = isSelected ? "\uECCA" : "\uEA3A",
                FontSize = 13,
                Foreground = isSelected ? redBrush : textSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            };
            Grid.SetColumn(radioIcon, 0);

            var label = new TextBlock
            {
                Text = Roasts.Excuses[idx],
                FontSize = 12.5,
                Foreground = textPrimary,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(label, 1);

            grid.Children.Add(radioIcon);
            grid.Children.Add(label);
            card.Child = grid;

            card.MouseLeftButtonUp += (_, _) =>
            {
                _selectedExcuseIndex = idx;
                RebuildExcusesList();
                UpdateStage1TimerUI();
            };

            ExcusesPanel.Children.Add(card);
        }
    }

    private void OnSecondTimerTick(object? sender, EventArgs e)
    {
        if (_stage == 1 && _isWindowActive && _stage1Remaining > 0)
        {
            _stage1Remaining--;
            UpdateStage1TimerUI();
        }
    }

    private void UpdateStage1TimerUI()
    {
        if (!_isWindowActive && _stage1Remaining > 0)
        {
            Stage1TimerLabel.Text = "Hey! Eyes on the shame window! Timer paused.";
            Stage1TimerLabel.Foreground = (Brush)FindResource("OrangeAccentBrush");
            Stage1TimerLabel.FontWeight = FontWeights.SemiBold;
        }
        else if (_stage1Remaining > 0)
        {
            Stage1TimerLabel.Text = $"Sit with your choices for {_stage1Remaining}s...";
            Stage1TimerLabel.Foreground = (Brush)FindResource("TextSecondaryBrush");
            Stage1TimerLabel.FontWeight = FontWeights.Normal;
        }
        else
        {
            Stage1TimerLabel.Text = _selectedExcuseIndex is null
                ? "Pick an excuse above to proceed."
                : string.Empty;
            Stage1TimerLabel.Foreground = (Brush)FindResource("TextSecondaryBrush");
            Stage1TimerLabel.FontWeight = FontWeights.Normal;
        }

        Stage1ContinueButton.Content = _stage1Remaining > 0
            ? $"Wait {_stage1Remaining}s..."
            : "Continue My Downfall \u2192";
        Stage1ContinueButton.IsEnabled = _stage1Remaining == 0 && _selectedExcuseIndex is not null;
    }

    private void OnStage1ContinueClick(object sender, RoutedEventArgs e)
    {
        _stage = 2;
        RenderStage();
    }

    // =========================================================================
    // STAGE 2: No-Paste Confession
    // =========================================================================

    private void OnConfessionPasteAttempted()
    {
        _pasteAttempts++;
        PasteBannerBorder.Visibility = Visibility.Visible;
        PasteBannerText.Text = _pasteAttempts == 1
            ? "Caught trying to Ctrl+V your dignity away. Type every shameful letter."
            : $"Attempt #{_pasteAttempts} to paste! Truly shameless. Use your fingers.";
    }

    private void OnConfessionTextChanged(object sender, TextChangedEventArgs e)
    {
        RenderConfessionHighlight();
    }

    private void RenderConfessionHighlight()
    {
        var typed = ConfessionInput.Text ?? string.Empty;
        var isExact = typed == _targetConfession;

        TargetConfessionText.Inlines.Clear();
        var greenBrush = (Brush)FindResource("GreenAccentBrush");
        var redBrush = (Brush)FindResource("RedAccentBrush");
        var redBg = new SolidColorBrush(Color.FromArgb(0x30, 0xEF, 0x44, 0x44));
        var mutedBrush = (Brush)FindResource("TextSecondaryBrush");

        var mismatchFound = false;
        for (var i = 0; i < _targetConfession.Length; i++)
        {
            var ch = _targetConfession[i];
            var run = new Run(ch.ToString());
            if (i < typed.Length)
            {
                if (!mismatchFound && typed[i] == ch)
                {
                    run.Foreground = greenBrush;
                }
                else
                {
                    mismatchFound = true;
                    run.Foreground = redBrush;
                    run.Background = redBg;
                }
            }
            else
            {
                run.Foreground = mutedBrush;
            }

            TargetConfessionText.Inlines.Add(run);
        }

        ConfessionCountText.Text = $"{typed.Length} / {_targetConfession.Length} characters";
        ConfessionCountText.Foreground = isExact ? greenBrush : mutedBrush;
        ConfessionInputBorder.BorderBrush = isExact ? greenBrush : (Brush)FindResource("BorderSubtleBrush");
        Stage2ContinueButton.IsEnabled = isExact;
    }

    private void OnStage2ContinueClick(object sender, RoutedEventArgs e)
    {
        _stage = 3;
        RenderStage();
    }

    // =========================================================================
    // STAGE 3: Chase Your Dignity (Dodging Button)
    // =========================================================================

    private void UpdateDodgeUI()
    {
        DodgeCountText.Text = $"{_dodgeClicks} / 5";
        DodgeStatusText.Text = Roasts.DodgeTaunts[Math.Min(_dodgeClicks, Roasts.DodgeTaunts.Count - 1)];

        if (_dodgeClicks < 5)
        {
            DodgeTargetButton.Visibility = Visibility.Visible;
            DodgeDoneOverlay.Visibility = Visibility.Collapsed;
            DodgeTargetLabel.Text = Roasts.DodgeButtonLabels[Math.Min(_dodgeClicks, Roasts.DodgeButtonLabels.Count - 1)];
        }
        else
        {
            DodgeTargetButton.Visibility = Visibility.Collapsed;
            DodgeDoneOverlay.Visibility = Visibility.Visible;
        }

        Stage3ContinueButton.IsEnabled = _dodgeClicks >= 5;
    }

    private void OnDodgeTargetMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dodgeClicks >= 5 || _dodgesLeftForTarget <= 0)
        {
            return;
        }

        _dodgesLeftForTarget--;
        DodgeStatusText.Text = "Too slow! Chasing tweets around a box like a cat with a laser pointer.";
        MoveTargetRandomly(animate: true);
    }

    private void OnDodgeTargetClick(object sender, RoutedEventArgs e)
    {
        if (_dodgeClicks >= 5)
        {
            return;
        }

        _dodgeClicks++;
        if (_dodgeClicks < 5)
        {
            _dodgesLeftForTarget = _dodgeClicks >= 2 ? 2 : 1;
            MoveTargetRandomly(animate: true);
        }

        UpdateDodgeUI();
    }

    private void MoveTargetRandomly(bool animate)
    {
        var arenaW = DodgeArena.ActualWidth > 100 ? DodgeArena.ActualWidth : 572;
        var arenaH = DodgeArena.ActualHeight > 60 ? DodgeArena.ActualHeight : 260;

        var btnW = DodgeTargetButton.ActualWidth > 20 ? DodgeTargetButton.ActualWidth : 130;
        var btnH = DodgeTargetButton.ActualHeight > 10 ? DodgeTargetButton.ActualHeight : 30;

        var minX = 14.0;
        var maxX = Math.Max(minX + 10, arenaW - btnW - 14);
        var minY = 14.0;
        var maxY = Math.Max(minY + 10, arenaH - btnH - 14);

        var nextX = RandomRange(minX, maxX);
        var nextY = RandomRange(minY, maxY);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var dx = nextX - _targetX;
            var dy = nextY - _targetY;
            if (Math.Sqrt(dx * dx + dy * dy) > 130)
            {
                break;
            }

            nextX = RandomRange(minX, maxX);
            nextY = RandomRange(minY, maxY);
        }

        if (animate)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var animX = new DoubleAnimation(_targetX, nextX, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease };
            var animY = new DoubleAnimation(_targetY, nextY, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease };
            DodgeTargetButton.BeginAnimation(Canvas.LeftProperty, animX);
            DodgeTargetButton.BeginAnimation(Canvas.TopProperty, animY);
        }
        else
        {
            DodgeTargetButton.BeginAnimation(Canvas.LeftProperty, null);
            DodgeTargetButton.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetLeft(DodgeTargetButton, nextX);
            Canvas.SetTop(DodgeTargetButton, nextY);
        }

        _targetX = nextX;
        _targetY = nextY;
    }

    private static double RandomRange(double min, double max) =>
        min + Random.Shared.NextDouble() * Math.Max(0, max - min);

    private void OnStage3ContinueClick(object sender, RoutedEventArgs e)
    {
        _currentMath = MathChallenge.Generate();
        MathAnswerInput.Clear();
        MathFeedbackText.Visibility = Visibility.Collapsed;
        _stage = 4;
        RenderStage();
    }

    // =========================================================================
    // STAGE 4: Prefrontal Cortex Math
    // =========================================================================

    private void RenderMathUI()
    {
        MathProgressPanel.Children.Clear();
        var greenBrush = (Brush)FindResource("GreenAccentBrush");
        var greenTint = (Brush)FindResource("GreenTintBrush");
        var textSecondary = (Brush)FindResource("TextSecondaryBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");

        for (var i = 0; i < 3; i++)
        {
            var solved = i < _mathSolved;
            var pill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = solved ? greenTint : new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                Text = solved ? "\uE73E" : "\uEA3A",
                FontSize = 12,
                Foreground = solved ? greenBrush : textSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            sp.Children.Add(new TextBlock
            {
                Text = $"Problem {i + 1}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = textPrimary,
                VerticalAlignment = VerticalAlignment.Center,
            });
            pill.Child = sp;
            MathProgressPanel.Children.Add(pill);
        }

        if (_mathSolved < 3)
        {
            MathActiveCard.Visibility = Visibility.Visible;
            MathDoneCard.Visibility = Visibility.Collapsed;
            MathPromptText.Text = _currentMath.Prompt;
        }
        else
        {
            MathActiveCard.Visibility = Visibility.Collapsed;
            MathDoneCard.Visibility = Visibility.Visible;
        }

        Stage4ContinueButton.IsEnabled = _mathSolved >= 3;
    }

    private void OnMathAnswerKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CheckMathAnswer();
            e.Handled = true;
        }
    }

    private void OnMathSubmitClick(object sender, RoutedEventArgs e) => CheckMathAnswer();

    private void CheckMathAnswer()
    {
        if (_currentMath.IsCorrect(MathAnswerInput.Text))
        {
            _mathSolved++;
            MathAnswerInput.Clear();
            MathFeedbackText.Visibility = Visibility.Collapsed;
            if (_mathSolved < 3)
            {
                _currentMath = MathChallenge.Generate();
            }
        }
        else
        {
            NativeMethods.BeepWarning();
            MathFeedbackText.Text = Roasts.RandomFrom(Roasts.MathWrongRoasts);
            MathFeedbackText.Visibility = Visibility.Visible;
            MathAnswerInput.Clear();
            _currentMath = MathChallenge.Generate();
        }

        RenderMathUI();
        if (_mathSolved < 3)
        {
            MathAnswerInput.Focus();
        }
    }

    private void OnStage4ContinueClick(object sender, RoutedEventArgs e)
    {
        _stage = 5;
        RenderStage();
    }

    // =========================================================================
    // STAGE 5: The 15-Second Hold of Shame
    // =========================================================================

    private void InitializeStage5()
    {
        Stage5GoalsPanel.Children.Clear();
        var unfinished = _controller.Store.UnfinishedGoals;
        if (unfinished.Count == 0)
        {
            Stage5GoalsCard.Visibility = Visibility.Collapsed;
        }
        else
        {
            Stage5GoalsCard.Visibility = Visibility.Visible;
            var orangeBrush = (Brush)FindResource("OrangeAccentBrush");
            foreach (var goal in unfinished.Take(3))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock
                {
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    Text = "\uEA3A",
                    FontSize = 11,
                    Foreground = orangeBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0),
                });
                row.Children.Add(new TextBlock
                {
                    Text = goal.Text,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("TextPrimaryBrush"),
                });
                Stage5GoalsPanel.Children.Add(row);
            }
        }

        UpdateStage5UI();
    }

    private void OnHoldMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_holdCompleted)
        {
            return;
        }

        EarlyReleaseText.Visibility = Visibility.Collapsed;
        _isHolding = true;
        HoldBarContainer.CaptureMouse();
        UpdateStage5UI();
    }

    private void OnHoldMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isHolding)
        {
            _isHolding = false;
            HoldBarContainer.ReleaseMouseCapture();
        }
    }

    private void OnHoldLostCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isHolding = false;
    }

    private void OnHoldTimerTick(object? sender, EventArgs e)
    {
        if (_stage != 5 || _holdCompleted)
        {
            return;
        }

        if (_isHolding && _isWindowActive)
        {
            _holdElapsed = Math.Min(HoldTargetSeconds, _holdElapsed + 0.05);
            if (_holdElapsed >= HoldTargetSeconds)
            {
                _holdCompleted = true;
                _isHolding = false;
                HoldBarContainer.ReleaseMouseCapture();
                EarlyReleaseText.Visibility = Visibility.Collapsed;
            }

            UpdateStage5UI();
        }
        else if (_holdElapsed > 0)
        {
            var formatted = _holdElapsed.ToString("0.0");
            EarlyReleaseText.Text = _isWindowActive
                ? $"Let go at {formatted}s! Almost showed self-control. Back to zero."
                : $"Switched windows at {formatted}s! Eyes on the shame button. Back to zero.";
            EarlyReleaseText.Visibility = Visibility.Visible;
            _holdElapsed = 0;
            _isHolding = false;
            UpdateStage5UI();
        }
    }

    private void UpdateStage5UI()
    {
        var tickerText = Roasts.HoldTicker[0].Text;
        foreach (var entry in Roasts.HoldTicker)
        {
            if (_holdElapsed >= entry.Threshold)
            {
                tickerText = entry.Text;
            }
        }

        HoldTickerText.Text = tickerText;
        HoldTickerText.Foreground = _holdCompleted
            ? (Brush)FindResource("OrangeAccentBrush")
            : (Brush)FindResource("TextPrimaryBrush");

        if (_holdCompleted)
        {
            HoldBarContainer.Visibility = Visibility.Collapsed;
            UnblockChoicesPanel.Visibility = Visibility.Visible;
        }
        else
        {
            HoldBarContainer.Visibility = Visibility.Visible;
            UnblockChoicesPanel.Visibility = Visibility.Collapsed;

            var progress = Math.Clamp(_holdElapsed / HoldTargetSeconds, 0.0, 1.0);
            var barWidth = HoldBarContainer.ActualWidth > 0 ? HoldBarContainer.ActualWidth : 580;
            HoldProgressFill.Width = barWidth * progress;
            HoldButtonLabel.Text = _isHolding
                ? $"HOLDING... {_holdElapsed:0.0}s / {HoldTargetSeconds:0}s (don't let go)"
                : "PRESS AND HOLD FOR 15 SECONDS";
        }
    }

    private void OnPass15MinClick(object sender, RoutedEventArgs e) =>
        _ = PerformUnblockAsync(TimeSpan.FromMinutes(15));

    private void OnFullUnblockClick(object sender, RoutedEventArgs e) =>
        _ = PerformUnblockAsync(null);

    private async Task PerformUnblockAsync(TimeSpan? relockAfter)
    {
        UnblockErrorText.Visibility = Visibility.Collapsed;
        Pass15MinButton.IsEnabled = false;
        FullUnblockButton.IsEnabled = false;

        var (success, error) = await _controller.CompleteUnblockAsync(relockAfter);
        if (success)
        {
            Close();
        }
        else
        {
            Pass15MinButton.IsEnabled = true;
            FullUnblockButton.IsEnabled = true;
            UnblockErrorText.Text = error ?? "Failed to unblock X.";
            UnblockErrorText.Visibility = Visibility.Visible;
        }
    }

    // =========================================================================
    // Bailout Footer
    // =========================================================================

    private void OnBailoutClick(object sender, RoutedEventArgs e)
    {
        _controller.RecordGauntletAbandoned();
        Close();
    }
}
