using WinUtil.Models;
using WinUtil.Services;
using WinUtil.ViewModels;

namespace WinUtil.Tests;

internal static class TaskListerShortcutTests
{
    private const uint ControlVirtualKey = 0x11;
    private const uint TaskVirtualKey = 'T';
    private const uint TaskScanCode = 0x14;
    private static readonly GlobalShortcut TaskShortcut = new()
    {
        Modifiers = GlobalShortcut.ControlModifier,
        VirtualKey = TaskVirtualKey,
        ScanCode = TaskScanCode
    };

    internal static void TaskListerShortcutCanBeAssignedTriggeredAndCleared()
    {
        var editor = new ShortcutSettingsViewModel(SpotlightActionCatalog.All, new SpotlightShortcuts());
        var setting = editor[SpotlightShortcuts.TaskListerBindingId];
        TestAssert.Equal(editor.TaskLister, setting);
        TestAssert.False(setting.IsAssigned);
        setting.Shortcut = TaskShortcut;

        var processor = new PhysicalShortcutProcessor();
        var bindings = editor.ToSpotlightShortcuts().GetBindings();
        TestAssert.Equal(new SpotlightShortcutBinding(SpotlightShortcuts.TaskListerBindingId, TaskShortcut), TestAssert.Single(bindings));
        processor.UpdateBindings(bindings);
        var modifier = new PhysicalKey(ControlVirtualKey, 0, false);
        var trigger = new PhysicalKey(TaskVirtualKey, TaskScanCode, false);
        processor.Process(new PhysicalKeyboardEvent(modifier, true));
        TestAssert.True(processor.Process(new PhysicalKeyboardEvent(trigger, true)).Suppress);
        TestAssert.Equal<string?>(null, processor.Process(new PhysicalKeyboardEvent(trigger, true)).ActionId);
        TestAssert.Equal<string?>(null, processor.Process(new PhysicalKeyboardEvent(trigger, false)).ActionId);
        TestAssert.Equal(SpotlightShortcuts.TaskListerBindingId, processor.Process(new PhysicalKeyboardEvent(modifier, false)).ActionId);

        setting.Shortcut = null;
        processor.UpdateBindings(editor.ToSpotlightShortcuts().GetBindings());
        processor.Process(new PhysicalKeyboardEvent(modifier, true));
        TestAssert.False(processor.Process(new PhysicalKeyboardEvent(trigger, true)).Suppress);
        processor.Process(new PhysicalKeyboardEvent(trigger, false));
        TestAssert.Equal<string?>(null, processor.Process(new PhysicalKeyboardEvent(modifier, false)).ActionId);
    }

    internal static void TaskListerShortcutRespectsPaletteAndPhysicalKeyConflicts()
    {
        var shortcuts = new SpotlightShortcuts { TaskLister = TaskShortcut };
        TestAssert.Equal<string?>(null, shortcuts.Validate());
        TestAssert.True((shortcuts with { Palette = TaskShortcut with { ScanCode = 0 } }).Validate() is not null);
        TestAssert.True((shortcuts with { Uuid = TaskShortcut with { ScanCode = 0 } }).Validate() is not null);
        TestAssert.True((shortcuts with { Uuid = TaskShortcut with { VirtualKey = 'X' } }).Validate() is not null);
        TestAssert.Equal<string?>(null, (shortcuts with { Uuid = TaskShortcut with { IsExtendedKey = true } }).Validate());
        var invalid = shortcuts with { TaskLister = TaskShortcut with { Modifiers = 0 } };
        TestAssert.True(invalid.Validate() is not null);
        TestAssert.Equal<GlobalShortcut?>(null, invalid.Normalize().TaskLister);
    }
}
