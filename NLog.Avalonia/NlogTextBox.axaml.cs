using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using NLog.Common;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Interactivity;

namespace NLog.Avalonia;

public class NlogTextBox : TemplatedControl
{
    // styledP auto generate
    public static readonly StyledProperty<int> NlogHeightProperty = AvaloniaProperty.Register<NlogTextBox, int>(
        nameof(NlogHeight));

    public int NlogHeight
    {
        get => GetValue(NlogHeightProperty);
        set => SetValue(NlogHeightProperty, value);
    }

    /// <summary>
    /// Maximum number of lines kept in the view. The oldest lines are dropped when exceeded.
    /// Set to 0 for unlimited (not recommended for long-running logging).
    /// </summary>
    public static readonly StyledProperty<int> MaxLineCountProperty =
        AvaloniaProperty.Register<NlogTextBox, int>(nameof(MaxLineCount), 500);

    public int MaxLineCount
    {
        get => GetValue(MaxLineCountProperty);
        set => SetValue(MaxLineCountProperty, value);
    }

    /// <summary>
    /// How often, in milliseconds, queued log events are flushed to the UI.
    /// Coalesces bursts of logs into a single UI update.
    /// </summary>
    public static readonly StyledProperty<double> FlushIntervalMsProperty =
        AvaloniaProperty.Register<NlogTextBox, double>(nameof(FlushIntervalMs), 150);

    public double FlushIntervalMs
    {
        get => GetValue(FlushIntervalMsProperty);
        set => SetValue(FlushIntervalMsProperty, value);
    }

    private static readonly RoutedEvent<RoutedEventArgs> ValueChangedEvent =
        RoutedEvent.Register<NlogTextBox, RoutedEventArgs>(nameof(ValueChanged), RoutingStrategies.Bubble);

    public event EventHandler<RoutedEventArgs> ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    protected virtual void OnValueChanged()
    {
        RoutedEventArgs args = new RoutedEventArgs(ValueChangedEvent);
        RaiseEvent(args);
    }
    
    public event EventHandler ItemAdded = delegate { };

    private TextBox? _textBox;
    private readonly ConcurrentQueue<LogEventInfo> _pending = new();
    private readonly Queue<string> _lines = new();
    private DispatcherTimer? _flushTimer;

    public NlogTextBox()
    {
        if (Design.IsDesignMode) return;
        foreach (var target in LogManager.Configuration.AllTargets.Where(t => t is NlogViewerTarget).Cast<NlogViewerTarget>())
        {
            target.LogReceived += LogReceived;
        }

        _flushTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(FlushIntervalMs)
        };
        _flushTimer.Tick += (_, _) => Flush();
        _flushTimer.Start();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FlushIntervalMsProperty && _flushTimer != null)
            _flushTimer.Interval = TimeSpan.FromMilliseconds(FlushIntervalMs);
    }

    // Called on NLog worker threads. Keep it cheap and UI-free; the timer drains the queue.
    private void LogReceived(AsyncLogEventInfo log)
    {
        _pending.Enqueue(log.LogEvent);
    }

    private void Flush()
    {
        if (_textBox == null || _pending.IsEmpty) return;

        bool added = false;
        while (_pending.TryDequeue(out var logEvent))
        {
            _lines.Enqueue(FormattedMessage(logEvent));
            ItemAdded(this, (NLogEvent)logEvent);
            added = true;
        }
        if (!added) return;

        // Trim oldest lines so the buffer (and the rebuilt string) stay bounded.
        int max = MaxLineCount;
        if (max > 0)
            while (_lines.Count > max)
                _lines.Dequeue();

        // Rebuild the text once per flush instead of concatenating per log event.
        _textBox.Text = string.Join(Environment.NewLine, _lines);
    }

    private static string FormattedMessage(LogEventInfo logEventInfo)
    {
        var time = logEventInfo.TimeStamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
        var level = logEventInfo.Level.ToString();
        var message = logEventInfo.Message;
        return $"{time} [{level}] {message}";
    }

    public void ClearMsg()
    {
        _lines.Clear();
        if (_textBox != null) _textBox.Text = "";
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _textBox = e.NameScope.Find<TextBox>("textBox1");
    }
}