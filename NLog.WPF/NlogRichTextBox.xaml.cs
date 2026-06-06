using NLog.Common;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NLog.WPF
{
    /// <summary>
    /// NlogRichTextBox.xaml 的交互逻辑
    /// </summary>
    public partial class NlogRichTextBox : UserControl
    {
        public event EventHandler ItemAdded = delegate { };

        public static readonly ICommand ClearCommand = new RoutedCommand("Clear", typeof(NlogRichTextBox));

        /// <summary>
        /// Visual Studio if you type "propdp" and then TabTab. 
        /// Property for <see cref="IsLightThemeProperty"/>.
        /// </summary>
        public static readonly DependencyProperty IsLightThemeProperty =
            DependencyProperty.Register(
                nameof(IsLightTheme),
                typeof(bool),
                typeof(NlogRichTextBox),
                new PropertyMetadata(false, (o, args) =>
                {
                    var tb = o as NlogRichTextBox;
                    tb?.ClearMsg();
                })
            );

        public bool IsLightTheme
        {
            get => (bool)GetValue(IsLightThemeProperty);
            set => SetValue(IsLightThemeProperty, value);
        }

        private int _MaxRowCount = 200;

        [Description("Document Max count."), Category("Data")]
        [TypeConverter(typeof(Int32Converter))]
        public int MaxRowCount
        {
            get { return _MaxRowCount; }
            set { _MaxRowCount = value; }
        }

        private double _FlushIntervalMs = 150;
        [Description("How often, in milliseconds, queued log events are flushed to the UI. Coalesces bursts of logs into a single UI update."), Category("Data")]
        [TypeConverter(typeof(DoubleConverter))]
        public double FlushIntervalMs
        {
            get { return _FlushIntervalMs; }
            set
            {
                _FlushIntervalMs = value;
                if (_flushTimer != null)
                    _flushTimer.Interval = TimeSpan.FromMilliseconds(value);
            }
        }

        private readonly ConcurrentQueue<LogEventInfo> _pending = new();
        private DispatcherTimer _flushTimer;

        public NlogRichTextBox()
        {
            InitializeComponent();
            if (!DesignerProperties.GetIsInDesignMode(this))
            {
                foreach (var target in LogManager.Configuration.AllTargets.Where(t => t is NlogViewerTarget)
                             .Cast<NlogViewerTarget>())
                {
                    target.LogReceived += LogReceived;
                }

                _flushTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(_FlushIntervalMs)
                };
                _flushTimer.Tick += (_, _) => Flush();
                _flushTimer.Start();
            }
            CommandBindings.Add(new CommandBinding(ClearCommand, ClearCommand_Executed));
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            foreach (AsyncLogEventInfo logs in NlogViewerTarget.DrainCachedLogs())
            {
                LogReceived(logs);
            }
        }

        // Called on NLog worker threads. Keep it cheap and UI-free; the timer drains the queue.
        protected void LogReceived(AsyncLogEventInfo log)
        {
            if (NotShowLogMessage(log.LogEvent)) return;
            _pending.Enqueue(log.LogEvent);
        }

        private bool NotShowLogMessage(LogEventInfo logEventInfo)
        {
            if (logEventInfo.Parameters is { Length: > 0 })
            {
                return logEventInfo.Parameters[0] is true;
            }
            return false;
        }

        private void Flush()
        {
            if (_pending.IsEmpty) return;

            var blocks = richTextBox1.Document.Blocks;
            bool added = false;
            while (_pending.TryDequeue(out var logEvent))
            {
                blocks.Add(BuildParagraph(logEvent));
                ItemAdded(this, (NLogEvent)logEvent);
                added = true;
            }

            // Trim oldest lines instead of wiping the whole document.
            while (MaxRowCount > 0 && blocks.Count > MaxRowCount && blocks.FirstBlock != null)
                blocks.Remove(blocks.FirstBlock);

            if (added)
                richTextBox1.ScrollToEnd();
        }

        private Paragraph BuildParagraph(LogEventInfo logEventInfo)
        {
            string time = logEventInfo.TimeStamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string level = logEventInfo.Level.ToString();
            string message = logEventInfo.Message;
            return new Paragraph(new Run($"{time} [{level}] {message}"))
            {
                Foreground = GetForeground(logEventInfo.Level)
            };
        }

        private Brush GetForeground(LogLevel level)
        {
            if (level == LogLevel.Warn) return Brushes.Orange;
            if (level == LogLevel.Error) return Brushes.Tomato;
            if (level == LogLevel.Debug) return Brushes.LightGray;
            return IsLightTheme ? Brushes.White : Brushes.Black;
        }

        public void ClearMsg()
        {
            richTextBox1.Document.Blocks.Clear();
        }

        private void ClearCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            ClearMsg();
        }

    }
}