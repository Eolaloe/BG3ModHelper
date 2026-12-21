using System.Windows;
using System.Windows.Media;

namespace BG3ModHelper.Views;

/// <summary>
/// Asks whether "Check for Updates" should use the community database (quick, almost no
/// Nexus API requests, may lag behind Nexus) or ask Nexus directly for every mod (full,
/// always current, about one API request per mod).
/// </summary>
public partial class CheckModeDialog : Window
{
    /// <summary>true = full Nexus check, false = quick DB check, null = cancelled.</summary>
    public bool? Choice { get; private set; }

    public bool RememberChoice => RememberBox.IsChecked == true;

    private static readonly TimeSpan OldDbThreshold = TimeSpan.FromDays(3);

    public CheckModeDialog(
        DateTimeOffset? dbLastUpdated,
        int             modCount,
        bool            hasNexusKey,
        int             hourlyRemaining,
        int             dailyRemaining)
    {
        InitializeComponent();
        WindowFit.Attach(this);

        // Quick: database age
        if (dbLastUpdated.HasValue)
        {
            var age   = DateTimeOffset.UtcNow - dbLastUpdated.Value;
            var local = dbLastUpdated.Value.ToLocalTime();
            DbAgeText.Text = $"Database last updated {local:MMM d, yyyy h:mm tt} ({FormatAge(age)})";
            if (age > OldDbThreshold)
            {
                DbAgeText.Text      += " — may be out of date";
                DbAgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xd9, 0x82, 0x00));
                DbAgeText.FontWeight = FontWeights.SemiBold;
            }
        }
        else
        {
            DbAgeText.Text       = "Database update time unknown — it may be out of date";
            DbAgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xd9, 0x82, 0x00));
            DbAgeText.FontWeight = FontWeights.SemiBold;
        }

        // Full: cost + remaining requests
        FullCostText.Text = $"Always current. Uses about {modCount:N0} Nexus API request{(modCount == 1 ? "" : "s")} (1 per mod).";
        RateText.Text = hourlyRemaining >= 0
            ? $"Remaining Nexus API requests: {hourlyRemaining:N0} this hour · {Math.Max(dailyRemaining, 0):N0} today."
            : "Nexus allows a limited number of API requests per hour and per day.";

        if (!hasNexusKey)
        {
            FullBtn.IsEnabled    = false;
            NoKeyText.Visibility = Visibility.Visible;
        }
    }

    private static string FormatAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1)  return "just now";
        if (age.TotalHours   < 1)  return $"{(int)age.TotalMinutes} min ago";
        if (age.TotalDays    < 1)  return $"{(int)age.TotalHours} hour{((int)age.TotalHours == 1 ? "" : "s")} ago";
        return $"{(int)age.TotalDays} day{((int)age.TotalDays == 1 ? "" : "s")} ago";
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        Choice       = false;
        DialogResult = true;
    }

    private void Full_Click(object sender, RoutedEventArgs e)
    {
        Choice       = true;
        DialogResult = true;
    }
}
