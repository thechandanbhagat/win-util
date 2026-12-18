using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinUtil.Services;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void TaskListPersistsTitlesCompletionAndOrder()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.PathFor("nested", "tasks.json");
        var store = new TaskListStore(path);
        TestAssert.Empty(store.Load());
        const int longTitleLength = 4096;
        var title = "Call Jo — 資料";
        var longTitle = new string('a', longTitleLength);
        store.Save([
            new TaskListEntry { Title = title, IsCompleted = true },
            new TaskListEntry { Title = longTitle, IsCompleted = false },
            new TaskListEntry { Title = title, IsCompleted = false }
        ]);

        var tasks = new TaskListStore(path).Load();
        TestAssert.SequenceEqual(new[] { title, longTitle, title }, tasks.Select(task => task.Title));
        TestAssert.SequenceEqual(new[] { true, false, false }, tasks.Select(task => task.IsCompleted));
        store.Save([]);
        TestAssert.Empty(store.Load());
    }

    internal static void TaskListRejectsMalformedStorageAndKeepsItIntact() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var path = directory.PathFor("tasks.json");
        foreach (var invalid in new[] { "{", "null", "[null]", "[{}]", "[{\"Title\":\"   \",\"IsCompleted\":false}]" })
        {
            File.WriteAllText(path, invalid);
            var view = new TaskListView(new TaskListStore(path));
            TestAssert.False(view.EntryPanel.IsEnabled);
            TestAssert.Equal(Visibility.Visible, view.ErrorPanel.Visibility);
            TestAssert.Equal(Visibility.Visible, view.RetryButton.Visibility);
            view.NewTaskTextBox.Text = "Keep my original data";
            view.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(invalid, File.ReadAllText(path));

            File.WriteAllText(path, "[]");
            view.RetryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.True(view.EntryPanel.IsEnabled);
            TestAssert.Equal(Visibility.Collapsed, view.ErrorPanel.Visibility);
        }
    });

    internal static void TaskListViewAddsTogglesAndRecoversFromSaveErrors() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var path = directory.PathFor("tasks.json");
        var store = new TaskListStore(path);
        var view = new TaskListView(store);
        var window = new Window { Content = view, ShowInTaskbar = false };
        try
        {
            window.Show();
            view.FocusNewTask();
            TestAssert.True(view.NewTaskTextBox.IsKeyboardFocused);
            view.NewTaskTextBox.Text = "  ";
            TestAssert.False(view.AddButton.IsEnabled);
            view.NewTaskTextBox.Text = "  Call Jo  ";
            var enter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view), Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            view.NewTaskTextBox.RaiseEvent(enter);
            TestAssert.True(enter.Handled);
            TestAssert.Equal("Call Jo", TestAssert.Single(store.Load()).Title);
            TestAssert.Equal(string.Empty, view.NewTaskTextBox.Text);
            TestAssert.Equal(Visibility.Collapsed, view.EmptyText.Visibility);
            view.UpdateLayout();

            var presenter = (ContentPresenter)view.TaskItems.ItemContainerGenerator.ContainerFromIndex(0);
            var checkbox = (CheckBox)view.TaskItems.ItemTemplate.FindName("TaskCheckBox", presenter);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                checkbox.SetCurrentValue(CheckBox.IsCheckedProperty, true);
                TestAssert.Equal(false, checkbox.IsChecked);
                TestAssert.False(TestAssert.Single(store.Load()).IsCompleted);
                TestAssert.Equal(Visibility.Visible, view.ErrorPanel.Visibility);
                view.NewTaskTextBox.Text = "Next";
                view.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TestAssert.Equal("Next", view.NewTaskTextBox.Text);
                TestAssert.Equal(1, view.TaskItems.Items.Count);
            }

            view.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(Visibility.Collapsed, view.ErrorPanel.Visibility);
            checkbox.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            var reopened = new TaskListView(new TaskListStore(path));
            TestAssert.True(((TaskListEntry)reopened.TaskItems.Items[0]).IsCompleted);
            TestAssert.Equal("Next", ((TaskListEntry)reopened.TaskItems.Items[1]).Title);
            checkbox.SetCurrentValue(CheckBox.IsCheckedProperty, false);
            TestAssert.False(store.Load()[0].IsCompleted);
        }
        finally { window.Close(); }
    });
}
