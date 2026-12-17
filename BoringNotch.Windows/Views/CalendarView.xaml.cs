using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BoringNotch;

/// <summary>
/// Week strip like BoringCalendar.swift. Windows offers no EventKit equivalent to
/// unpackaged apps, so this shows dates only and links out to the Calendar app.
/// </summary>
public partial class CalendarView : UserControl
{
    private DateTime _selected = DateTime.Today;
    private DateTime _weekStart;

    public CalendarView()
    {
        InitializeComponent();
        _weekStart = StartOfWeek(DateTime.Today);
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue)
            {
                _selected = DateTime.Today;
                _weekStart = StartOfWeek(_selected);
                Build();
            }
        };
        Build();
    }

    private static DateTime StartOfWeek(DateTime d)
    {
        int first = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        int diff = ((int)d.DayOfWeek - first + 7) % 7;
        return d.Date.AddDays(-diff);
    }

    private void Build()
    {
        var culture = CultureInfo.CurrentCulture;
        MonthText.Text = _weekStart.AddDays(3).ToString("MMMM yyyy", culture);
        SelectedText.Text = _selected.ToString("dddd, d MMMM", culture);

        DaysGrid.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            var day = _weekStart.AddDays(i);
            bool isToday = day.Date == DateTime.Today;
            bool isSelected = day.Date == _selected.Date;

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = culture.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek).ToUpperInvariant(),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            stack.Children.Add(new TextBlock
            {
                Text = day.Day.ToString(culture),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
            });

            Brush bg = Brushes.Transparent;
            if (isSelected) bg = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
            else if (isToday) bg = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255));

            var tile = new Border
            {
                Background = bg,
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(2, 0, 2, 0),
                Padding = new Thickness(0, 6, 0, 6),
                Cursor = Cursors.Hand,
                Child = stack,
                Tag = day,
            };
            tile.MouseLeftButtonUp += (s, _) =>
            {
                _selected = (DateTime)((Border)s).Tag;
                Build();
            };
            DaysGrid.Children.Add(tile);
        }
    }

    private void Prev_Click(object sender, RoutedEventArgs e) { _weekStart = _weekStart.AddDays(-7); Build(); }
    private void Next_Click(object sender, RoutedEventArgs e) { _weekStart = _weekStart.AddDays(7); Build(); }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        _selected = DateTime.Today;
        _weekStart = StartOfWeek(_selected);
        Build();
    }

    private void OpenCalendar_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("outlookcal:") { UseShellExecute = true });
        }
        catch
        {
            try { Process.Start(new ProcessStartInfo("ms-clock:") { UseShellExecute = true }); }
            catch (Exception ex) { Logger.Log(ex, "Open calendar"); }
        }
    }
}
