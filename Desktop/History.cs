using System.Windows;
using System.Windows.Controls;
using static Fretline.Paint;

namespace Fretline;

public partial class MainWindow
{
    void Statistics(object sender, RoutedEventArgs e)
    {
        modal = true;
        var content = new StackPanel { Margin = new(26) };
        var dialog = new Window
        {
            Owner = this,
            Title = "Practice history",
            Width = 580,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        content.Children.Add(new TextBlock { Text = instrument.Name, FontSize = 26, FontWeight = FontWeights.Bold });
        var records = profile.History.Where(x => x.Key.StartsWith(instrument.Id + "/") && x.Value.Played > 0).ToArray();
        int played = records.Sum(x => x.Value.Played), correct = records.Sum(x => x.Value.Correct);
        content.Children.Add(new TextBlock
        {
            Margin = new(0, 7, 0, 18),
            TextWrapping = TextWrapping.Wrap,
            Text = played == 0 ? "Play a lesson to see your accuracy and best results here."
                : $"{correct} of {played} plucks correct across all keys. Choose a lesson to practice again."
        });
        foreach (var item in records.OrderBy(x => x.Value.Correct / (double)x.Value.Played))
        {
            var parts = item.Key.Split('/');
            var unit = course.FirstOrDefault(l => l.Title == parts[2]);
            if (unit == null) continue;
            int key = parts.Length == 4 ? int.Parse(parts[3]) : profile.Key;
            var r = item.Value;
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = unit.DisplayTitle(Names) + (unit.Transposable ? $" in {Names.Format(Music.Notes.Keys[key])}" : ""), FontSize = 16 });
            panel.Children.Add(new TextBlock
            {
                Foreground = Color("#59697E"),
                Margin = new(0, 5, 0, 0),
                Text = $"{r.Correct}/{r.Played} correct   ·   {r.Completions} complete" +
                    (unit.Speed != null ? $"   ·   Best on time {r.BestOnTime}/{unit.Steps.Length}" :
                     r.Completions > 0 ? $"   ·   Best first try {r.BestUnaided}/{unit.Steps.Length}" : "")
            });
            var button = new Button { Content = panel, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 7) };
            button.Click += (_, _) =>
            {
                dialog.Close();
                loading = true;
                Keys.SelectedIndex = profile.Key = key;
                loading = false;
                LoadLesson(unit.Title);
            };
            content.Children.Add(button);
        }
        dialog.ShowDialog();
        modal = false;
        Ready();
    }
}
