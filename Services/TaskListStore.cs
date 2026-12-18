using System.IO;
using System.Text.Json;

namespace WinUtil.Services;

internal sealed class TaskListEntry
{
    public required string Title { get; init; }
    public required bool IsCompleted { get; set; }
}

internal sealed class TaskListStore
{
    private readonly string filePath;

    internal TaskListStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinUtil", "tasks.json"))
    {
    }

    internal TaskListStore(string filePath) => this.filePath = Path.GetFullPath(filePath);

    internal IReadOnlyList<TaskListEntry> Load()
    {
        try
        {
            using var file = File.OpenRead(filePath);
            var tasks = JsonSerializer.Deserialize<List<TaskListEntry>>(file);
            if (tasks is null || tasks.Any(task => string.IsNullOrWhiteSpace(task?.Title)))
            {
                throw new JsonException("The saved task list contains an invalid entry.");
            }

            return tasks;
        }
        catch (FileNotFoundException)
        {
            return [];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    internal void Save(IEnumerable<TaskListEntry> tasks)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, tasks);
            }

            File.Move(temporaryPath, filePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
