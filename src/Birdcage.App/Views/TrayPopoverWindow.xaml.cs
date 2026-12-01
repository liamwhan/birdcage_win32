using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Birdcage.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace Birdcage.App.Views;

public partial class TrayPopoverWindow : Window
{
    private readonly AppController _controller;
    private readonly Action _onQuitRequested;
    private bool _allowClose;

    public event Action? PopoverHidden;

    public TrayPopoverWindow(AppController controller, Action onQuitRequested)
    {
        InitializeComponent();
        _controller = controller;
        _onQuitRequested = onQuitRequested;

        _controller.PropertyChanged += OnControllerPropertyChanged;
        Deactivated += OnWindowDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnWindowClosing;
        SizeChanged += (_, _) => PositionNearTray();

        RefreshUI();
    }

    public void ShowNearTray()
    {
        RefreshUI();
        Show();
        UpdateLayout();
        PositionNearTray();
        Activate();
    }

    public void AllowCloseAndClose()
    {
        _allowClose = true;
        Close();
    }

    private void PositionNearTray()
    {
        if (!IsVisible)
        {
            return;
        }

        var workArea = SystemParameters.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : 420;

        Left = Math.Max(workArea.Left + 8, workArea.Right - width - 8);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - height - 8);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (IsVisible)
        {
            Hide();
            PopoverHidden?.Invoke();
        }
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            PopoverHidden?.Invoke();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.System && e.SystemKey == Key.F4)
        {
            e.Handled = true;
            if (_controller.IsBlocked)
            {
                _onQuitRequested();
            }
            else
            {
                Hide();
                PopoverHidden?.Invoke();
            }
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            if (_controller.IsBlocked)
            {
                _onQuitRequested();
            }
            else
            {
                Hide();
                PopoverHidden?.Invoke();
            }
        }
    }

    private void OnControllerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(RefreshUI);
            return;
        }

        RefreshUI();
    }

    private void RefreshUI()
    {
        var blocked = _controller.IsBlocked;
        var greenBrush = (Brush)FindResource("GreenAccentBrush");
        var greenTint = (Brush)FindResource("GreenTintBrush");
        var orangeBrush = (Brush)FindResource("OrangeAccentBrush");
        var orangeTint = (Brush)FindResource("OrangeTintBrush");

        // Header status
        StatusDot.Fill = blocked ? greenBrush : orangeBrush;
        StatusDotGlow.Color = blocked ? Color.FromRgb(0x22, 0xC5, 0x5E) : Color.FromRgb(0xF9, 0x73, 0x16);

        StatusPillText.Text = blocked ? "CAGED" : "OPEN";
        StatusPillText.Foreground = blocked ? greenBrush : orangeBrush;
        StatusPillBorder.Background = blocked ? greenTint : orangeTint;

        if (blocked)
        {
            var elapsed = DurationFormatter.Short(_controller.Store.CurrentSessionDurationSeconds(_controller.Now));
            StatusSubtitleText.Text = $"X / Twitter blocked \u00B7 {elapsed}";
        }
        else if (_controller.RelockRemainingSeconds is { } rem and > 0)
        {
            StatusSubtitleText.Text = $"Pass active \u00B7 auto-relocks in {DurationFormatter.Countdown(rem)}";
        }
        else
        {
            StatusSubtitleText.Text = "X / Twitter is currently unblocked";
        }

        // Primary CTA
        PrimaryActionButton.IsEnabled = !_controller.IsBusy;
        if (blocked)
        {
            PrimaryActionButton.Style = (Style)FindResource("RedSubtleButton");
            PrimaryActionIcon.Text = "\uE785"; // Unlock icon
            PrimaryActionLabel.Text = "Unblock X (Walk of Shame)...";
        }
        else
        {
            PrimaryActionButton.Style = (Style)FindResource("GreenProminentButton");
            PrimaryActionIcon.Text = "\uE72E"; // Lock icon
            PrimaryActionLabel.Text = _controller.IsBusy ? "Locking X..." : "Lock X / Twitter Now";
        }

        // Status banner
        if (_controller.StatusBanner is { } banner)
        {
            BannerBorder.Visibility = Visibility.Visible;
            BannerText.Text = banner.Text;
            var (icon, fg, bg) = banner.Kind switch
            {
                StatusBannerKind.Success => ("\uE73E", greenBrush, greenTint),
                StatusBannerKind.Warning => ("\uE7BA", orangeBrush, orangeTint),
                StatusBannerKind.Error => ("\uE783", (Brush)FindResource("RedAccentBrush"), (Brush)FindResource("RedTintBrush")),
                _ => ("\uE946", (Brush)FindResource("BlueAccentBrush"), (Brush)FindResource("BlueTintBrush")),
            };
            BannerIcon.Text = icon;
            BannerIcon.Foreground = fg;
            BannerBorder.Background = bg;
        }
        else
        {
            BannerBorder.Visibility = Visibility.Collapsed;
        }

        // 1-click helper prompt
        HelperCard.Visibility = _controller.IsHelperInstalled ? Visibility.Collapsed : Visibility.Visible;
        InstallHelperButton.IsEnabled = !_controller.IsBusy;

        // Goals
        RebuildGoalsList();

        // Stats
        var stats = _controller.Store.TodayStats;
        var focus = DurationFormatter.Short(_controller.Store.Snapshot(blocked, _controller.Now).CurrentFocusSeconds(_controller.Now));
        StatFocusedValue.Text = focus;
        StatPeeksValue.Text = stats.PeeksBlocked.ToString();
        StatResistedValue.Text = stats.UnblockAttemptsAbandoned.ToString();

        // Footer Quit lock
        QuitLockedLabel.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        QuitButton.Visibility = blocked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RebuildGoalsList()
    {
        var goals = _controller.Store.Goals;
        ClearDoneButton.Visibility = goals.Any(g => g.Done) ? Visibility.Visible : Visibility.Collapsed;

        if (goals.Count == 0)
        {
            EmptyGoalsHint.Visibility = Visibility.Visible;
            GoalsScrollViewer.Visibility = Visibility.Collapsed;
            GoalsListPanel.Children.Clear();
            return;
        }

        EmptyGoalsHint.Visibility = Visibility.Collapsed;
        GoalsScrollViewer.Visibility = Visibility.Visible;
        GoalsListPanel.Children.Clear();

        var greenBrush = (Brush)FindResource("GreenAccentBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");
        var textSecondary = (Brush)FindResource("TextSecondaryBrush");

        foreach (var goal in goals)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(5, 4, 5, 4),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var toggleBtn = new Button
            {
                Style = (Style)FindResource("GhostLinkButton"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Content = new TextBlock
                {
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    Text = goal.Done ? "\uE73E" : "\uEA3A",
                    FontSize = 14,
                    Foreground = goal.Done ? greenBrush : textSecondary,
                },
            };
            var goalId = goal.Id;
            toggleBtn.Click += (_, _) => _controller.Store.ToggleGoal(goalId);
            Grid.SetColumn(toggleBtn, 0);

            var label = new TextBlock
            {
                Text = goal.Text,
                FontSize = 12.5,
                Foreground = goal.Done ? textSecondary : textPrimary,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                TextDecorations = goal.Done ? TextDecorations.Strikethrough : null,
            };
            label.MouseLeftButtonUp += (_, _) => _controller.Store.ToggleGoal(goalId);
            Grid.SetColumn(label, 1);

            var deleteBtn = new Button
            {
                Style = (Style)FindResource("GhostLinkButton"),
                Visibility = Visibility.Hidden,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Delete goal",
                Content = new TextBlock
                {
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    Text = "\uE74D",
                    FontSize = 11.5,
                    Foreground = textSecondary,
                },
            };
            deleteBtn.Click += (_, _) => _controller.Store.DeleteGoal(goalId);
            Grid.SetColumn(deleteBtn, 2);

            row.MouseEnter += (_, _) =>
            {
                row.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
                deleteBtn.Visibility = Visibility.Visible;
            };
            row.MouseLeave += (_, _) =>
            {
                row.Background = Brushes.Transparent;
                deleteBtn.Visibility = Visibility.Hidden;
            };

            grid.Children.Add(toggleBtn);
            grid.Children.Add(label);
            grid.Children.Add(deleteBtn);
            row.Child = grid;
            GoalsListPanel.Children.Add(row);
        }
    }

    private void OnPrimaryActionClick(object sender, RoutedEventArgs e)
    {
        if (_controller.IsBlocked)
        {
            _controller.RequestOpenGauntlet();
        }
        else
        {
            _ = _controller.BlockNowAsync();
        }
    }

    private void OnInstallHelperClick(object sender, RoutedEventArgs e)
    {
        _ = _controller.InstallHelperAsync();
    }

    private void OnDismissBannerClick(object sender, RoutedEventArgs e)
    {
        _controller.StatusBanner = null;
    }

    private void OnClearDoneClick(object sender, RoutedEventArgs e)
    {
        _controller.Store.ClearCompletedGoals();
    }

    private void OnAddGoalClick(object sender, RoutedEventArgs e) => SubmitNewGoal();

    private void OnNewGoalKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SubmitNewGoal();
            e.Handled = true;
        }
    }

    private void OnNewGoalTextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrWhiteSpace(NewGoalInput.Text);
        NewGoalPlaceholder.Visibility = string.IsNullOrEmpty(NewGoalInput.Text) ? Visibility.Visible : Visibility.Collapsed;
        AddGoalButton.IsEnabled = hasText;
    }

    private void SubmitNewGoal()
    {
        var text = NewGoalInput.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _controller.Store.AddGoal(text);
        NewGoalInput.Clear();
    }

    private void OnFocusPageClick(object sender, RoutedEventArgs e)
    {
        _controller.OpenBlockedPreview();
    }

    private void OnQuitClick(object sender, RoutedEventArgs e)
    {
        _onQuitRequested();
    }
}
