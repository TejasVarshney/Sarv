using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Sarv.Shell.Logic;
using Windows.Foundation;

namespace Sarv.Shell.Island;

/// <param name="IsMoving">Whether Windows' animations are on.</param>
internal sealed record FaceStyle(global::Windows.UI.Color Ink, LevelMeter Meter, double Widest, bool IsMoving);

/// <summary>What is in the pill for one <see cref="IslandView"/>. For the next view there is a new one.</summary>
internal sealed partial class IslandFace : UserControl
{
    private const double LineHeight = 22;
    private const int CaptionLines = 2;
    private const double OpenWidth = 440;
    private const double SideGap = 10;

    private readonly FaceStyle _style;
    private double _captionHeight;

    public IslandFace(IslandView view, FaceStyle style)
    {
        InitializeComponent();
        _style = style;
        View = view;
        MaxWidth = style.Widest;
        if (IsSmall)
        {
            Rows.Padding = default;
            Rows.Children.Clear();
            if (view.Kind == IslandKind.Dot)
            {
                Rows.Children.Add(new InkSign(SignKind.Dot, style.Ink, null, false));
            }

            Pill = view.Kind == IslandKind.Dot ? new(44, 12, IslandPlace.FromTop) : new(80, 4, 0);
        }
        else
        {
            Fill();
        }
    }

    public event Action<IslandAction>? Pressed;

    public event Action<string>? Asked;

    /// <summary>It needs another size, because the student wanted to see more.</summary>
    public event Action? Resized;

    public IslandView View { get; private set; }

    /// <summary>The size this needs, and where it belongs. Known once <see cref="Fit"/> was called.</summary>
    public Pill Pill { get; private set; }

    /// <summary>Whether the details of a problem are open. Set it before <see cref="Fit"/>.</summary>
    public bool IsMoreOpen
    {
        get => More.Visibility == Visibility.Visible;
        set => More.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsSmall => View.Kind is IslandKind.Dot or IslandKind.Line;

    public TextBox TextBox => Question;

    public Button? ButtonFor(IslandAction action)
    {
        var label = View.Buttons.FirstOrDefault(b => b.Action == action)?.Label;
        return new[] { Beside, Below, BesideQuestion }.SelectMany(r => r.Children).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == label);
    }

    /// <summary>What the student typed so far must not be lost because a button changes.</summary>
    public bool CanBecome(IslandView next) => View.HasTextBox && next.HasTextBox && next.Kind == View.Kind;

    public void Become(IslandView next)
    {
        var keepsMore = IsMoreOpen && next.Detail == View.Detail;
        View = next;
        Fill();
        IsMoreOpen = keepsMore;
        Fit();
    }

    /// <summary>Finds out the size. Call it in the window: before that, buttons and signs have none.</summary>
    public void Fit()
    {
        if (!IsSmall)
        {
            ArrangeButtons();
            Resize();
            MoveAlong();
        }

        TakePlace();
    }

    private void TakePlace() => (Width, Height, Margin) = (Pill.Width, Pill.Height, new(0, Pill.Top, 0, 0));

    /// <summary>Shows the details of a problem, or hides them again.</summary>
    public void ShowMore()
    {
        IsMoreOpen = !IsMoreOpen;
        Resize();
        TakePlace();
        Resized?.Invoke();
    }

    /// <summary>A control like this has nothing for screen readers unless it says so, and could announce nothing.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void Fill()
    {
        var view = View;
        var kind = view.Kind switch
        {
            IslandKind.Listening => SignKind.Voice,
            IslandKind.Thinking => SignKind.Thinking,
            IslandKind.Speaking => SignKind.Speaking,
            _ => (SignKind?)null,
        };
        Sign.Child = kind is { } sign ? new InkSign(sign, _style.Ink, _style.Meter, _style.IsMoving) : null;
        Said.Text = view.Text ?? view.Caption?.Text ?? "";
        Words.Visibility = Said.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        // Without a sign the words need the room that the round end takes.
        Sign.Visibility = kind is null ? Visibility.Collapsed : Visibility.Visible;
        Words.Margin = new(kind is null ? SideGap : 0, 0, 0, 0);

        Beside.Children.Clear();
        Below.Children.Clear();
        BesideQuestion.Children.Clear();
        foreach (var button in view.Buttons)
        {
            var row = view.Kind == IslandKind.Open && button.Action is IslandAction.Board or IslandAction.Boards or IslandAction.Settings ? BesideQuestion : Beside;
            row.Children.Add(Make(button));
        }

        // The island opens while the pointer is on its way to one of the drawings' buttons, so they stay where they were.
        First.HorizontalAlignment = view.Kind == IslandKind.Open ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;

        Question.PlaceholderText = Texts.Get(Text.AskAnything);
        AutomationProperties.SetName(Question, Question.PlaceholderText);
        Asking.Visibility = view.HasTextBox ? Visibility.Visible : Visibility.Collapsed;
        IsMoreOpen = false;
        Detail.Text = view.Detail ?? "";
    }

    /// <summary>One line when it fits. Otherwise a caption wraps beside its buttons, and a message gets them below.</summary>
    private void ArrangeButtons()
    {
        var hasWords = Words.Visibility == Visibility.Visible;
        var unlimited = new Size(double.PositiveInfinity, double.PositiveInfinity);
        Beside.Measure(unlimited);
        Said.Measure(unlimited);
        var room = _style.Widest - Rows.Padding.Left - Rows.Padding.Right - Words.Margin.Left - SideGap;
        if (View.Kind != IslandKind.Caption && hasWords && Said.DesiredSize.Width + Beside.DesiredSize.Width > room)
        {
            while (Beside.Children.FirstOrDefault() is { } button)
            {
                Beside.Children.RemoveAt(0);
                Below.Children.Add(button);
            }
        }

        Below.Visibility = Below.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Below.HorizontalAlignment = View.Kind == IslandKind.Problem ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        Beside.Visibility = Beside.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Beside.Margin = new(hasWords ? SideGap : 0, 0, 0, 0);
        Words.Margin = Words.Margin with { Right = Beside.Children.Count > 0 ? 0 : SideGap };
        First.Visibility = Sign.Child is not null || hasWords || Beside.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Resize()
    {
        (Width, Height, Margin) = (double.NaN, double.NaN, default);
        Rows.MinWidth = View.HasTextBox ? Math.Min(OpenWidth, _style.Widest) : 0;
        Words.Height = double.NaN;
        (Said.MinWidth, More.Height) = (0, double.NaN);
        InvalidateMeasure();
        Measure(new Size(_style.Widest, double.PositiveInfinity));

        // Sizes are rounded to pixels. A line that is a fraction too narrow in the end would become two.
        Said.MinWidth = Math.Ceiling(Said.DesiredSize.Width);

        // By itself it would be higher than one line, for a scroll bar that is not there.
        More.Height = Math.Min(More.MaxHeight, Math.Ceiling(Detail.DesiredSize.Height));
        Measure(new Size(_style.Widest, double.PositiveInfinity));
        _captionHeight = Said.DesiredSize.Height;
        if (View.Caption is not null && _captionHeight > CaptionLines * LineHeight)
        {
            Words.Height = CaptionLines * LineHeight;
            Said.VerticalAlignment = VerticalAlignment.Top;
            Measure(new Size(_style.Widest, double.PositiveInfinity));
        }

        Pill = new(Math.Ceiling(DesiredSize.Width), Math.Max(40, Math.Ceiling(DesiredSize.Height)), IslandPlace.FromTop);
    }

    /// <summary>Moves a caption of more than two lines up while its sentence is spoken.</summary>
    private void MoveAlong()
    {
        if (View.Caption is not { } caption || double.IsNaN(Words.Height))
        {
            return;
        }

        // In any other panel WinUI cuts off what does not fit, before it is moved, and nothing would come after the first
        // two lines. A Canvas lets its contents be as large as they want.
        Said.Width = Math.Ceiling(Said.DesiredSize.Width);
        Words.Children.Clear();
        Words.Children.Add(new Canvas { Width = Said.Width, Height = Words.Height, Children = { Said } });

        var move = new CaptionMove(_captionHeight, CaptionLines * LineHeight, caption.Length);

        var visual = ElementCompositionPreview.GetElementVisual(Said);
        var compositor = visual.Compositor;
        ElementCompositionPreview.GetElementVisual(Words).Clip = compositor.CreateInsetClip();
        ElementCompositionPreview.SetIsTranslationEnabled(Said, true);
        var along = compositor.CreateScalarKeyFrameAnimation();
        along.Duration = move.End - move.Start;
        along.DelayTime = move.Start;
        along.InsertKeyFrame(0, 0);

        // Without animations it goes from line to line.
        along.InsertKeyFrame(1, (float)-move.Distance, _style.IsMoving
            ? compositor.CreateLinearEasingFunction()
            : compositor.CreateStepEasingFunction((int)Math.Ceiling(move.Distance / LineHeight)));
        visual.StartAnimation("Translation.Y", along);
    }

    private Button Make(IslandButton button)
    {
        // During an answer the words need the room, so its buttons are signs.
        var sign = button.Action switch
        {
            IslandAction.Stop => "\uEE95",
            IslandAction.Clear when View.Kind is IslandKind.Caption or IslandKind.Speaking or IslandKind.Thinking => "\uE75C",
            IslandAction.Settings => "\uE713",
            IslandAction.Dismiss => "\uE711",
            _ => null,
        };
        var made = new Button
        {
            Content = sign ?? button.Label,
            Style = (Style)Application.Current.Resources[sign is null ? "IslandButtonStyle" : "IslandSignStyle"],
        };
        AutomationProperties.SetName(made, button.Label);
        if (sign is not null)
        {
            ToolTipService.SetToolTip(made, button.Label);
        }

        made.Click += (_, _) =>
        {
            if (button.Action == IslandAction.More)
            {
                ShowMore();
                return;
            }

            Pressed?.Invoke(button.Action);
        };
        return made;
    }

    private void OnQuestionKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == global::Windows.System.VirtualKey.Enter && !string.IsNullOrWhiteSpace(Question.Text))
        {
            e.Handled = true;
            var question = Question.Text;
            Question.Text = "";
            Asked?.Invoke(question);
        }
    }
}
