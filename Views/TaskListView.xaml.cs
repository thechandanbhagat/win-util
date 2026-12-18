using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinUtil.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using UserControl = System.Windows.Controls.UserControl;

namespace WinUtil.Views;

internal partial class TaskListView : UserControl
{
    private readonly TaskListStore store;
    private readonly ObservableCollection<TaskListEntry> tasks = [];

    internal TaskListView() : this(new TaskListStore()) { }

    internal TaskListView(TaskListStore store)
    {
        this.store = store;
        InitializeComponent();
        TaskItems.ItemsSource = tasks;
        LoadTasks();
    }

    internal void FocusNewTask()
    {
        if (EntryPanel.IsEnabled) { NewTaskTextBox.Focus(); }
        else { RetryButton.Focus(); }
    }

    private void LoadTasks()
    {
        try
        {
            var savedTasks = store.Load();
            tasks.Clear();
            foreach (var task in savedTasks) { tasks.Add(task); }
            EntryPanel.IsEnabled = true;
            EmptyText.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            EntryPanel.IsEnabled = false;
            EmptyText.Visibility = Visibility.Collapsed;
            ShowError($"Could not load your tasks. {error.Message}", allowRetry: true);
        }
    }

    private void HandleRetry(object sender, RoutedEventArgs e)
    {
        LoadTasks();
        FocusNewTask();
    }

    private void HandleInputChanged(object sender, TextChangedEventArgs e) =>
        AddButton.IsEnabled = !string.IsNullOrWhiteSpace(NewTaskTextBox.Text);

    private void HandleInputKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddTask();
            e.Handled = true;
        }
    }

    private void HandleAdd(object sender, RoutedEventArgs e) => AddTask();

    private void AddTask()
    {
        var title = NewTaskTextBox.Text.Trim();
        if (!EntryPanel.IsEnabled || title.Length == 0) { return; }

        var task = new TaskListEntry { Title = title, IsCompleted = false };
        if (!TrySave(tasks.Append(task))) { return; }

        tasks.Add(task);
        EmptyText.Visibility = Visibility.Collapsed;
        NewTaskTextBox.Clear();
        FocusNewTask();
    }

    private void HandleCompletionChanged(object sender, RoutedEventArgs e)
    {
        var checkBox = (CheckBox)sender;
        if (checkBox.DataContext is not TaskListEntry task || task.IsCompleted == checkBox.IsChecked) { return; }

        var previous = task.IsCompleted;
        task.IsCompleted = checkBox.IsChecked == true;
        if (!TrySave(tasks))
        {
            task.IsCompleted = previous;
            checkBox.SetCurrentValue(CheckBox.IsCheckedProperty, previous);
        }
    }

    private bool TrySave(IEnumerable<TaskListEntry> updatedTasks)
    {
        try
        {
            store.Save(updatedTasks);
            ErrorPanel.Visibility = Visibility.Collapsed;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowError($"Could not save your tasks. {error.Message}", allowRetry: false);
            return false;
        }
    }

    private void ShowError(string message, bool allowRetry)
    {
        ErrorText.Text = message;
        RetryButton.Visibility = allowRetry ? Visibility.Visible : Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Visible;
    }
}
