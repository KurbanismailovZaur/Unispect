# Unispect 1.0.2 for Unity 6.7

[Overview](../README.md) · [Русский](Guide.ru.md) · [Open in Notion](https://app.notion.com/p/Unispect-English-43fb35befbee817dafdad03e5f30b9a2)

Place member snippets in a MonoBehaviour or ScriptableObject with `using UnityEngine;` and `using Unispect;`. Put editor extensions in an Editor-only assembly.

- [Getting started](#getting-started)
- [Inspector layout](#inspector-layout)
- [Controls and previews](#controls-and-previews)
- [Collections](#collections)
- [Managed references](#managed-references)
- [Inspector actions](#inspector-actions)
- [Validation rules](#validation-rules)
- [Project Validator](#project-validator)
- [Editor extensions](#editor-extensions)
- [Unity 6.7 and maintenance](#unity-67-and-maintenance)

## Getting started

Install the package, build a working inspector and try the seven examples in Unity.

### Installation and assemblies

Unispect 1.0.2 requires Unity 6.7 (6000.7) or later. Run this command in the project folder with the OpenUPM CLI installed.

```sh
openupm add com.codomaster.unispect@1.0.2
```

To install from Git, open Window → Package Management → Package Manager, choose Install package from git URL and enter `https://github.com/KurbanismailovZaur/Unispect.git#v1.0.2`. Use one installation method per project.

Add `using Unispect;` to your scripts. Projects with assembly definitions need a reference to `Unispect`. Editor extensions also need `Unispect.Editor` in an Editor-only assembly.

Unity supplies the UI Elements, JSON Serialize and IMGUI modules. The inspector, validator and examples use UI Toolkit. There is no Localization dependency. Unity Pipeline is optional and supplies the CLI command.

Open Tools → Unispect → Examples. If the menu is missing, check the project compiler errors and the Unity version before editing your data.

### Your first inspector

Save the file as `Weapon.cs` outside an Editor folder. Each attribute describes one part of the interface. Unity still owns the asset and its serialized data.

```csharp
using UnityEngine;
using Unispect;

[CreateAssetMenu(menuName = "Game/Weapon")]
[HideMonoScript]
public sealed class Weapon : ScriptableObject
{
    [BoxGroup("Stats"), Required]
    public string id;

    [BoxGroup("Stats"), Slider(1, 100)]
    public int damage = 15;

    public bool burst;

    [ShowIf(nameof(burst)), MinCount(2), Unique]
    public string[] effects = { "flash", "smoke" };

    [Button("Reset damage", Confirm = "Restore the default damage?")]
    private void ResetDamage() => damage = 15;
}
```

Use Assets → Create → Game → Weapon. Leave `id` empty to see a required-value message. Enter `bow` to clear it.

Enable Burst, enter the same effect twice and inspect the duplicate. Change Damage, press Reset damage, confirm and then use Undo. You should get the previous damage back.

Visibility controls the field in the inspector. Rules still check hidden fields when you scan the asset.

### Interactive examples

Open Tools → Unispect → Examples. Each page creates a temporary ScriptableObject. Switching pages or clicking Reset discards the sample edits. View code opens its source.

- In Inspector, choose Healer and disable Dash. Healing becomes editable and Cooldown disappears. Search for `short dash` to open Notes.
- In Tables, click Power, search for `lumen` and enable Errors. Two matching rows become one duplicate.
- In Dictionaries, edit a price, then try a repeated SKU.
- In References, switch Frost to Spark. Review Damage and Freeze Time before applying.
- In Buttons, add a number, stop a running task and try cancelling a confirmation.
- In Validation, set the price to zero and fix a repeated ID.
- In Previews, select a texture and inspect the mesh.

![Inspector with groups, sliders and tabs](Images/Inspector.png)

## Inspector layout

Control what Unity displays, organize complex objects and handle multi-object selection.

### Fields, properties and callbacks

Unity stores serialized fields. Use `[ShowInInspector]` for a calculated property or a nonserialized value. A getter can run when a panel opens, a search starts or the value is checked. Keep it free of side effects.

```csharp
[OnValueChanged(nameof(UpdateLabel))]
public int count = 3;

[ShowInInspector, ReadOnly]
public int Cost => count * 5;

[ShowInInspector, DisplayAsString]
public string Status { get; private set; } = "Ready";

private void UpdateLabel(int value) => Status = $"Count {value}";
```

Change Count from 3 to 4. Cost becomes 20 and the status reads Count 4. The callback takes zero arguments or the new value and returns `void`. Prefer `nameof` so renamed members stay connected.

`[ReadOnly]` disables editing. `[DisplayAsString]` formats the value as text. `[HideMonoScript]` on the class hides the script field. Opening a null property leaves it null.

A property setter can update its backing data. Unity persistence, prefab overrides and Undo apply to the serialized part of an object. If a button or setter writes elsewhere, manage that state explicitly.

### Boxes, foldouts and tabs

Use the same group name to put fields together. A slash creates a nested group. Declare a group on the class when you need a shared heading, initial open state or a toggle.

```csharp
using Unispect;
using UnityEngine;

[DeclareFoldoutGroup("Movement", Expanded = true)]
[DeclareToggleGroup("Dash", nameof(hasDash))]
public sealed class Movement : MonoBehaviour
{
    [Group("Movement"), Unit("m/s")] public float speed = 5;
    [Group("Dash")] public bool hasDash;
    [Group("Dash"), Unit("s")] public float cooldown = 2;

    [TabGroup("Details", "Stats")] public int stamina = 10;
    [TabGroup("Details", "Notes"), PropertyTextArea] public string notes;
}
```

The Dash header edits `hasDash`. Turning it off disables the content. The tabs share the same group name and use different page names.

Choose `BoxGroup`, `FoldoutGroup`, `HorizontalGroup` or `VerticalGroup` directly on members. The class-level equivalents are `DeclareBoxGroup`, `DeclareFoldoutGroup`, `DeclareHorizontalGroup` and `DeclareVerticalGroup`. `DeclareTabGroup` works with `[Group("Details"), Tab("Stats")]`.

`[GroupNext("Movement")]` includes the annotated member and following members until `[UnGroupNext]` or `[GroupNext]`. An explicit group on one member takes precedence. Set `[PropertyOrder(-1)]` to move a member earlier in the drawing order.

### Conditions and multiple objects

A condition can read a field, readable property or parameterless function on the owning object. The default expected value is `true`. A second argument supplies another value.

```csharp
public enum Role { Scout, Healer }

[EnumToggleButtons] public Role role;
public bool advanced;
[EnableIf(nameof(role), Role.Healer)] public int healing = 10;
[ShowIf(nameof(advanced))] public float cooldown;
[ShowInPlayMode, ReadOnly] public float remaining;
```

Select a Scout and a Healer in either order. Healing stays visible and disabled because one target disallows editing. With different values of Advanced, Cooldown shows the same protection. If all objects hide a field, the field disappears.

Use `HideIf` and `DisableIf` to invert a condition. Mode-specific attributes are `ShowInPlayMode`, `HideInPlayMode`, `EnableInPlayMode` and `DisableInPlayMode`, with the corresponding `InEditMode` variants.

A missing source disables the affected control and produces a configuration issue. When values differ, check the mixed-value indicator before editing all selected objects.

The same rules apply to the checkbox in a toggle group header. Unispect checks the whole selection again when you click. When comparing numbers or enums, pass an explicit value of the matching type. For example, `[ShowIf(nameof(level), 2)]` compares an integer field to 2. A condition without a comparison value expects a Boolean.

### Labels, units and messages

Keep the stored value in its original unit. A label, unit or color changes its presentation. Use a message to explain the consequence of a setting.

```csharp
[Title("Timing", Subtitle = "Shared by every wave")]
[LabelText("Interval"), LabelWidth(110), Unit("s")]
[PropertyTooltip("Delay between two waves")]
[Slider(0, 30)] public float interval = 3;

[PropertySpace(6), Indent, GUIColor("#4F9BCE")]
[InfoBox("Waves start together.", MessageLevel.Warning, VisibleIf = nameof(Simultaneous))]
[PropertyTextArea(2, 5)] public string notes;

private bool Simultaneous => interval == 0;
```

Set Interval to zero. The message appears above Notes. `[HideLabel]` removes a caption. `[GUIColor]` accepts an HTML color, numeric components or a member such as `"$Tint"` returning a Color.

Prefix a dynamic label or tooltip with `$`, for example `[LabelText("$Caption")]`. A static text string needs no prefix. `InfoBox` displays guidance. Use validation rules for conditions that must appear in reports.

### Search and field navigation

Use Search inspector at the top of the panel. It matches field names, labels, group titles and values without distinguishing case. Object references match by name. Matching groups and tabs open while you search.

In Examples → Inspector, enter `short dash`. The Notes tab opens on its matching value. Clear the query to return to the previous layout. In Tables, enter `lumen` to see both records with that ID.

Large tables delay filtering briefly while you type. A local Filter rows query narrows the global result. Clear both queries if a row seems to be missing.

From Tools → Unispect → Validator use Open or double-click a message. The inspector clears its query, opens the matching branch and locates the row even on another page. Unlock the Inspector first. Custom editors need to host a Unispect panel to reveal fields.

## Controls and previews

Choose an input for each value and show enough context to edit it safely.

### Sliders, intervals and enums

Use `Slider` on an int or float. Set limits directly or read them from named members. `MinMaxSlider` edits a pair of numbers stored in a Vector2 or Vector2Int.

```csharp
public enum Shape { Ring, Line, Cone }

public float minSpeed = 1;
public float maxSpeed = 15;

[Slider(nameof(minSpeed), nameof(maxSpeed)), Unit("m/s")]
public float speed = 5;

[MinMaxSlider(0, 60), Unit("s")]
public Vector2Int delay = new(3, 10);

[EnumToggleButtons] public Shape shape;
```

Change Max Speed to 8. The slider picks up the new limit. For multiple objects the editable interval is the intersection of valid ranges. Add a validation rule if imported values must also respect the range.

`EnumToggleButtons` displays an option for each enum value. Keep labels short when the inspector is narrow.

A dynamic slider limit must return a finite number. The validator checks the source signature without running your code. For a property typed as an interface such as `IComparable`, the inspector checks the returned value when drawing the control.

### Dropdown and AssetDropdown

Use `Dropdown` for values that come from code. Use `AssetDropdown` when a designer must pick a Unity asset from the project.

```csharp
[Dropdown(nameof(Regions))]
public string origin = "harbor";

private static DropdownList<string> Regions => new()
{
    { "North harbor", "harbor" },
    { "Pine ridge", "ridge" }
};

[Required, AssetDropdown("t:Texture2D", "Assets", AllowNone = false)]
public Texture2D icon;
```

North harbor stores the ID `harbor`. The provider may also return an array or another IEnumerable of compatible values. For long lists the popup supports search. Set `Searchable = false` to hide the search field. When editing multiple targets, only common choices are available.

AssetDropdown uses AssetDatabase filters and optional search folders. It caches the search paths and weak references until the project changes. Override `AssetDropdownAttribute.GetDisplayName` to format the displayed name. `[Required]` or `AllowNone = false` removes the empty choice.

For a text dropdown return `string[]`, a list of strings or `DropdownList<string>`. A single string is an invalid source. The validator checks the declared type without running a user method. For untyped sequences, the control checks each actual value.

Unispect checks the shared choices again when you confirm. If another selected object no longer offers the chosen value, the menu leaves all targets unchanged. Finish pending edits and open the menu again to see the current list.

### Scenes, tags, layers, shaders and animation

These controls give designers the names already present in the project. Store a full scene path when two scenes share a name.

```csharp
[Scene(BuildOnly = true, StorePath = true)] public string scenePath;
[Tag] public string targetTag = "Player";
[Layer] public int layer;

public Animator animator;
[AnimatorParameter(nameof(animator))] public string trigger;

public Material material;
[MaterialProperty(nameof(material))] public string colorProperty;
```

A string stores a scene name by default. An integer stores the index among enabled build scenes. Editor assemblies can use SceneAsset. A layer accepts a name or index.

Assign the Animator controller or Material before opening the dependent dropdown. A string field stores the parameter or property name. An int stores its hash or property ID. Use names in assets intended to outlive a session, particularly for shader properties.

`AnimatorParameter` reads an `Animator` or a `RuntimeAnimatorController`. Enable the Animation module. A missing module or an incompatible member such as an integer is reported as a configuration error.

### Nested fields, assets and mesh previews

Keep a small serializable struct on one row with `InlineProperty`. Use `InlineEditor` to edit a referenced ScriptableObject or MonoBehaviour in place. The edited reference may be shared by multiple objects.

```csharp
[System.Serializable]
public struct Limits
{
    public float min;
    public float max;
}

[InlineProperty(LabelWidth = 65)] public Limits range;
[InlineEditor(Expanded = true)] public ScriptableObject tuning;
[PreviewObject(90)] public Texture2D icon;
public Material previewMaterial;
[PreviewMesh(180, Material = nameof(previewMaterial))] public Mesh model;
```

Open Details to edit the referenced object. Cycles stop at the already displayed reference. For mixed references select one object first.

Drag the mesh to rotate it, scroll to zoom and double-click to reset the camera. The mesh preview requires a graphics device. An empty texture or mesh slot stays editable.

## Collections

Filter and edit large sets of data without losing source indices or values on other objects.

### Lists, arrays and page size

Use `ListDrawerSettings` when each row needs the full inspector. Set the label to a member on the element to identify rows without expanding them.

```csharp
[System.Serializable]
public class Wave
{
    [Required] public string id;
    public int count;
}

[ListDrawerSettings(ElementLabel = nameof(Wave.id), PageSize = 10)]
public Wave[] waves = System.Array.Empty<Wave>();
```

The default page size is 20. Use a value from 1 to 500. The footer changes the current page and page size. A larger table can contain many rows while only the current page has visible controls.

`Expanded` sets the initial state. `AlwaysExpanded` removes the collapse control. `ShowIndex`, `HideSize`, `HideAddButton`, `HideRemoveButton` and `Draggable` configure the available operations. `HideArraySize` is another name for `HideSize`.

For multiple selected objects, only the shared prefix has editable rows. Adding to [1, 2] and [9, 8] preserves both original sequences. Extra rows on longer objects stay on those objects.

### TableList and TableColumn

A catalog becomes easier to compare when each property has its own column. Use `Unique` to catch repeated IDs. The row number always points into the source list.

```csharp
[System.Serializable]
public class Item
{
    [TableColumn("ID", Width = 140), NotEmpty] public string id;
    [TableColumn(Width = 75)] public int power;
    [TableColumn("Cost", Width = 80)] public int price;
    [TableColumn(Hidden = true)] public string comment;
}

[TableList(Searchable = true, Sortable = true, PageSize = 20,
    ShowOnlyInvalid = false), Unique(nameof(Item.id))]
public System.Collections.Generic.List<Item> items = new();
```

Click a column heading once for ascending order, twice for descending order and a third time to restore source order. Sorting changes the view. Dragging rows in the unfiltered source order changes the data.

Use `[TableList(nameof(Item.id), nameof(Item.price))]` to choose columns and their order. A right-click in the row gutter opens Show full row, including fields omitted from the table. On narrow panels, columns can stack vertically.

Search matches contents, including nested fields and referenced object names. Use Errors to keep only invalid rows. For short lists click Filter to reveal search. Set `ShowOnlyInvalid = true` to start filtered.

![Table with two selected rows and a duplicate ID](Images/Tables.png)

### Selecting, copying and moving rows

Select rows with the checkboxes on the left. Shift extends a range. The header checkbox selects the current page. All selects every matching row across pages. Clear drops the selection.

- Copy places the selected data in the Unispect row clipboard. Paste appends compatible rows.
- Duplicate copies the selected entries inside the collection. Remove deletes the current selection. Check the selection count first.
- With focus in the row gutter or action strip, use Ctrl or Cmd with A, C, V or D. Delete removes rows. Text fields keep their editing shortcuts.
- Drag the grip in source order. Clear search and sorting before moving rows. Use the context menu to move to the start or end.

For multiple targets the clipboard keeps each object's data separately and checks object identity on paste. The clipboard is temporary. Entering Play Mode or unloading code clears it. For reflected data, Undo requires a serialized backing field.

### Unity 6.7 dictionaries

Add `[SerializeField]` to a Dictionary field even if the field is public. Unity 6.7 omits dictionary fields without this attribute from its serialization backend. Use `DictionaryDrawerSettings` to add filtering and custom headers.

```csharp
[SerializeField, DictionaryDrawerSettings(
    KeyLabel = "SKU", ValueLabel = "Credits", KeyWidth = 0.55f)]
public System.Collections.Generic.Dictionary<string, int> prices = new()
{
    { "bronze", 30 },
    { "gold", 120 }
};

[ShowInInspector, DictionaryDrawerSettings(Expanded = false)]
public System.Collections.Generic.Dictionary<string, int> SessionPrices { get; set; }
    = new(System.StringComparer.OrdinalIgnoreCase);
```

Unity can retain rows with duplicate or null keys in serialized data while omitting them from the runtime dictionary. The inspector marks ignored rows. Change or remove the invalid key, save, reopen and check the count. The Errors filter locates ignored rows.

`KeyWidth` is a fraction from 0.1 to 0.9. To use the built-in layout, specify Unity’s `[DictionaryDisplay]` without `DictionaryDrawerSettings`.

A reflected dictionary keeps its original comparer when edited. The second example uses a temporary case-insensitive dictionary. Edit one object at a time for dictionaries, since the same row number can refer to unrelated keys.

If a dictionary edited through reflection uses a class as a key, changing a field of an existing key could break lookup by hash. Nested fields of that key are read-only, including fields of objects referenced by a struct key. Replace the whole key with a distinct value. Unispect checks the replacement before changing the dictionary.

![Dictionary showing a duplicate key](Images/Dictionary.png)

## Managed references

Choose a SerializeReference type and review the data that will move with it.

### TypeFilter and TypeMenu

SerializeReference lets one field hold different implementations. Provide a sequence of types to `TypeFilter` and set a category and label with `TypeMenu`. The last part of the path becomes the displayed name.

```csharp
public interface IAbility { }

[System.Serializable, TypeMenu("Elemental/Frost")]
public sealed class Frost : IAbility
{
    public int damage = 18;
    public float freezeTime = 3;
}

[System.Serializable, TypeMenu("Elemental/Spark")]
public sealed class Spark : IAbility
{
    public int damage = 8;
    public int jumps = 2;
}

[SerializeReference, TypeFilter(nameof(Available))]
public IAbility skill = new Frost();

private System.Type[] Available() =>
    new[] { typeof(Frost), typeof(Spark) };
```

Use concrete, serializable, non-generic classes with a parameterless constructor. Filter results must be assignable to the declared type. UnityEngine.Object references use ordinary object fields.

The menu searches the displayed name, category, class, namespace and assembly. For multiple owners, only types offered by every filter are available. Filters run again when you apply the change. Use `[HideReferencePicker]` where users should only edit the existing instance.

### Switching type without losing compatible fields

Choose Tools → Unispect → Examples → References and open the Skill type menu. Select Spark. Keep compatible fields preserves `damage = 18`. The Discard line lists `freezeTime`. The new `jumps` field keeps Spark’s default value of 2.

The preview matches fields by name and assignable type. Mark a renamed destination with Unity’s `FormerlySerializedAs`. For example, replace the destination field in Spark with the declaration below.

```csharp
[UnityEngine.Serialization.FormerlySerializedAs("damage")]
public int power = 8;
```

Review Keep and Discard for each selected target. Disable Keep compatible fields to start the new type with its defaults. The selected type is instantiated only when the change is applied. If the source changes while the menu is open, reopen the picker and check the new preview.

For serialized data you can use Undo. To keep a shared graph intact, also check any other fields referring to the original instance.

If the field, its parent or its group becomes unavailable while the picker is open, Unispect cancels the change. Finish pending edits in the inspector and reopen the picker to review current values before applying.

### Recovering a missing type

An asset can lose its type after a class or assembly is renamed. Before saving the asset, keep a version-control copy and use Copy data in the missing-type panel. A missing type is also a `ManagedReference` error in the validator.

1. If the class still exists under a new name, use MovedFrom. Paste the generated attribute on the new class, compile and reopen the unchanged asset. This is the preferred route for nested object graphs.
2. To replace a record manually, select one object. If Unity cannot link the reference ID to a field, check the original class, assembly, ID and payload against the asset. The panel lists the object's missing records for explicit selection.
3. Choose Recover, select the destination type and review the fields. Scalar values, certain inline vectors and colors, and resolvable asset references can be recovered. Complex nested blocks and arrays can require manual migration.
4. If the preview reports losses, review your backup before allowing the discard. Save a copy, reload and run the validator again. Check all fields sharing the original reference.

Unispect keeps unassigned records when another empty field might still need them. It never automatically clears every missing type in the object.

## Inspector actions

Expose a method with parameters, confirm an operation or show progress while awaiting a task.

### Buttons, parameters and confirmation

Put a short action next to a field with `InlineButton`. Use `Button` on a method for a separate action. A confirmation message adds Run and Cancel before the method is called.

```csharp
[InlineButton(nameof(Increment), "+ 1")]
public int count = 3;

private void Increment() => count++;

[Button("Add")]
private void Add(int amount = 5) => count += amount;

[Button("Clear count", Confirm = "Set the counter to zero?")]
private void ClearCount() => count = 0;
```

Press Add with the default parameter. The counter changes from 3 to 8. Press Clear count and cancel with Escape. Count stays at 8.

Arguments support common numbers, strings, enums, Unity objects, vectors, colors, nullable value types and one-dimensional arrays of supported elements. Optional values initialize the inputs. Unsupported signatures disable the action and produce a configuration message.

Instance methods run once on each selected owner. Static methods run once per invocation. Undo covers the synchronous serialized edits on the recorded targets. For changes after an await, external files and unrelated objects, manage the appropriate Undo and persistence in the method.

### Progress, cancellation and repeated clicks

Return a Task or an awaitable such as Unity’s Awaitable. A `CancellationToken` adds Stop. An `IProgress<float>` parameter adds a progress bar. Unispect provides both arguments automatically.

```csharp
[Button("Prepare preview")]
private async System.Threading.Tasks.Task PrepareAsync(
    System.Threading.CancellationToken token,
    System.IProgress<float> progress)
{
    for (int step = 1; step <= 20; step++)
    {
        await System.Threading.Tasks.Task.Delay(100, token);
        progress.Report(step / 20f);
    }
}
```

Report values between 0 and 1. When several owners run the same method the bar shows the mean fraction. With no reporter the button still shows elapsed time.

The same in-flight action stays locked across inspectors for overlapping targets. Stop requests cancellation. Your method must observe the token. Leaving the mode requests cancellation, so end asynchronous work before updating destroyed objects.

Exceptions appear beside the action. Avoid async void and coroutines. The inspector needs an observable completion to release the lock and report errors.

## Validation rules

Report an issue where it occurs and offer a fix only when the intended value is clear.

### Required values, paths and asset references

Use `Required` to catch a missing reference or blank string. A severity changes how the validator treats the result. Add a custom message that tells the user what to do.

```csharp
[Required("Assign a source texture."), AssetsOnly]
public Texture2D texture;

[SceneObjectsOnly] public Transform spawnPoint;

[PathExists(Severity = ValidationSeverity.Warning)]
public string exportFolder = "Assets";
```

`AssetsOnly` accepts persistent Unity assets. `SceneObjectsOnly` checks scene GameObjects and their components. Both rules support collections of Unity objects. Add `Required` for a mandatory single reference.

`PathExists` accepts an existing file or directory. Relative paths start at the project folder. Use a project-relative path in shared data so another machine can check it.

Choose `ValidationSeverity.Error`, `Warning` or `Info`. Errors fail a report. A strict scan can also fail on warnings. A bad attribute signature is always reported as a configuration problem.

![Inline messages and a repair action](Images/Validation.png)

### Unique, NotEmpty and size limits

Use `Unique` on an array, list or dictionary. Pass a member name to compare one value inside each element.

```csharp
[System.Serializable]
public struct Reward
{
    [NotEmpty] public string id;
    public int amount;
}

[MinCount(3), MaxCount(10), Unique(nameof(Reward.id))]
public System.Collections.Generic.List<Reward> rewards = new();

[Unique, NotEmpty]
public string[] tags = { "shop", "quest", "shop" };
```

The last tag refers to duplicate index 0. Editing one occurrence clears the issue. Row numbers and serialized paths start at zero even if a table is sorted.

`NotEmpty` rejects null, zero length and strings containing only whitespace. `MinCount` and `MaxCount` check collection size or string length. A negative limit or a minimum above the maximum is a configuration error.

On a dictionary, `Unique` compares values. Unity's ignored duplicate and null keys are reported separately. Keys are never rewritten by a validator fix.

### Finding a missing component

Use RequiredGet on a writable component field, array or List on a MonoBehaviour. It proposes an assignment without writing anything during a scan.

```csharp
using UnityEngine;
using Unispect;

public sealed class Turret : MonoBehaviour
{
    [RequiredGet(IncludeSelf = false, InChildren = true, IncludeInactive = true)]
    public Transform[] mounts;

    [RequiredGet(nameof(DefaultPivot))]
    public Transform pivot;

    private Transform DefaultPivot => transform;
}
```

Add two children to the turret and leave Mounts empty. Review the proposed assignment. `IncludeSelf` defaults to true. Enable `InParents` to include ancestors. The search removes repeated components. A single field takes the first match.

A named source must return a compatible value. For a different repair, `[Required(FixAction = nameof(ResetPivot), FixLabel = "Use root")]` can call a method that assigns the value or returns its replacement. No candidate means the issue needs a manual decision.

### ValidateInput and repairs

Use a method to check a relationship between fields. A validator should only read data until the user applies a repair.

```csharp
public int capacity = 20;

[ValidateInput(nameof(CheckStock))]
public int stock = 25;

private ValidationResult CheckStock(int value)
{
    if (value <= capacity)
        return ValidationResult.Valid;

    return ValidationResult.Error("Stock exceeds capacity.")
        .WithFix(() => stock = capacity, "Use capacity");
}
```

Start with Stock at 25. Use capacity changes it to 20. Decreasing Capacity triggers the dependent check again. Calling Undo restores the previous serialized state.

The method may accept the field value or take no parameters. It can return a bool, a string with the problem, or a `ValidationResult`. A true bool or a blank string means success. Use `Warning` or `Info` when appropriate.

A missing method, invalid signature or thrown exception becomes an issue. Other fields still run. Restrict a fix to its target. The validator checks the latest result before applying and checks again afterwards.

## Project Validator

Start with a small scope, inspect each issue and verify the result after applying fixes.

### Choosing what to scan

Open Tools → Unispect → Validator. Pick a scope and press Scan. For an initial check, select a single configuration asset and use Selection.

- Selection checks selected assets, folders or GameObject hierarchies. In the Hierarchy context menu choose Unispect → Validate hierarchy.
- Open Scenes checks loaded scenes and the open prefab stage. Hierarchy markers show the issue count for affected live objects. Click a marker to open the first result.
- Assets checks ScriptableObject assets and sub-assets. Specific asset validators can add other types to the scan.
- Prefabs and Scenes restrict the scan to their respective files, including inactive objects.
- Project combines the asset, prefab and scene scans under Root. It checks GameObjects, missing scripts, MonoBehaviours and additional component types targeted by custom rules.
- Changed uses tracked paths from the current edit session. Entering or leaving Play Mode clears that history. For a reproducible CI check, pass explicit paths.

The status line reports objects checked and issues shown. A file can contain several objects, and a single object can have several issues. A successful scan with zero checked objects deserves a second look at the scope and exclusions.

![Project validation results and filters](Images/Validator.png)

### Live checks, paths and ignored warnings

Enable Live to recheck edits while the window is open. A change to a project file replaces its previous results. Changes to the selection or open scenes can trigger a full rescan of that scope.

Paths & exclusions accepts a Root such as `Assets/GameData`. Separate Exclude entries with a semicolon, for example `Assets/Vendor;Assets/GameData/Old.asset`. The Exclude file context action adds a file to this window's list.

Filter results by object, path, message, rule or type. The severity toggles and Fixable change the visible list. Export JSON still contains the entire active report.

Right-click a warning on a saved object and choose Ignore this warning in project. Restore it under Paths & exclusions → Ignored warnings in this project. The entry uses the GlobalObjectId, object type, field path, rule, occurrence and message. A changed message or an error stays visible.

Project-wide exceptions are saved in `ProjectSettings/UnispectWarnings.asset`. Review that file before committing it. Inspector, window and CI scans all read the same list. Unsaved objects need a persistent ID first.

### Previewing and undoing repairs

1. Run Scan and enable Fixable. Narrow the results by folder or rule if needed.
2. Choose Fix for one issue or Preview fixes for the visible results. Review the proposed action and the target of each change. The preview lists named repairs. Arbitrary user code runs only on Apply.
3. Clear any actions you do not want and press Apply. If a target is stale, read-only or no longer fails the same rule, the validator can skip it. Review the applied and skipped counts.
4. Check the refreshed results. Use one Undo to revert the batch of recorded serialized changes. Save the affected assets and scenes yourself when satisfied.

The scan opens closed scenes for preview and closes those previews. Opening an issue or applying a scene fix can load a scene additively. Inspect it before saving. Fixes are disabled during Play Mode.

Keep repairs small and deterministic. An exception or an ineffective fix causes a rollback on its recorded target. Changes to other objects, network operations and file writes need their own handling.

![Four repairs ready for review](Images/Repairs.png)

### Editor API and JSON reports

Place the example in an Editor assembly that references `Unispect.Editor`. Call the validation API on Unity's main thread. The asynchronous version yields between groups of objects, so the editor can handle input.

```csharp
using System.Threading;
using System.Threading.Tasks;
using Unispect.Editor;

public static class DataChecks
{
    public static async Task<string> Run(CancellationToken token)
    {
        var options = new ValidationOptions
        {
            Scope = ValidationScope.Project,
            Root = "Assets",
            Exclusions = new[] { "Assets/Vendor" },
            FailOnWarnings = true
        };

        ValidationReport report = await UnispectValidator.ScanAsync(options, token);
        return report.ToJson();
    }
}
```

`UnispectValidator.Scan(options)` runs synchronously. `Check(target)` checks one object. Pass `Check(target, "stock")` only when that branch changed. Dynamic checks run again and unchanged branches can reuse results. Call `TryFix(issue, out string error)` for a single known, editable target.

`ValidationReport.Valid` is true only for Passed. Invalid means there are errors or strict warnings. Failed means the scan encountered a problem. Cancelled is an incomplete result. A file enumeration or one large object may take more than one frame budget.

JSON contains `status`, `valid`, `objects`, `errors`, `warnings`, `info` and `issues`. Each issue records the asset and object paths, GlobalObjectId when available, type, field path, rule, severity, message and optional fix label.

### Unity CLI and CI

Install `com.unity.pipeline` version 1.0.0 or later and use a running Unity editor for the project. Execute these commands in the project directory. Replace the sample paths with files in your project.

```sh
unity status --json
unity command unispect validate --scope project --root Assets --json
unity command unispect validate --scope changed --paths "Assets/Data/A.asset;Assets/Data/B.asset" --json
unity command unispect validate --scope prefabs --exclude Assets/Vendor --fail-on-warnings --json
```

The scope accepts `project`, `assets`, `prefabs`, `scenes`, `open-scenes`, `selection` or `changed`. For one saved object pass `--global-id` with its full ID from the previous report. Do not combine it with `--paths` or selection-based scopes.

The command only reads data. A successful check returns zero. Treat a nonzero exit, a missing report or `valid: false` as a failed CI step. Store stdout separately from stderr for JSON parsing. No fixes are applied automatically.

For a fresh CI workspace, supply changed paths from your version control system. The Changed scope only knows what the current editor observed.

## Editor extensions

Host a panel in a custom editor, build controls with UI Toolkit and add rules for your project.

### Custom editors and windows

Unispect registers fallback editors for MonoBehaviour and ScriptableObject. An explicit CustomEditor keeps precedence. To integrate it, derive your editor from UnispectEditor or return `UnispectInspector.Create(serializedObject)` from CreateInspectorGUI.

Here is a self-contained tool window for quick calculations. Save it under Editor.

```csharp
using UnityEditor;
using Unispect;
using Unispect.Editor;

public sealed class TravelWindow : UnispectEditorWindow
{
    [MenuItem("Tools/Travel time")]
    private static void Open() => GetWindow<TravelWindow>("Travel");

    [Unit("m")] public float distance = 80;
    [Slider(1, 20), Unit("m/s")] public float speed = 5;
    [ShowInInspector, ReadOnly, Unit("s")]
    public float Duration => distance / speed;
}
```

Open Tools → Travel time. The initial result is 16 seconds. If you embed the panel manually in EditorWindow, keep its SerializedObject alive, add the visual element and call `panel.Bind(source)` using UnityEditor.UIElements. Unbind before disposing the source.

Use `UnispectInspector.Refresh(root)` when an external tool changes a value outside serialized binding. `[DrawWithUnity]` delegates a field to Unity’s PropertyField. `[DrawWithUnispect]` opts a nested object into the Unispect layout.

### Drawers and processors

A drawer can replace the default field or wrap it. Add a public, concrete class with a public parameterless constructor to an Editor assembly. Unity's TypeCache discovers it after compilation.

```csharp
using System;
using System.Reflection;
using UnityEngine.UIElements;
using Unispect.Editor;

public sealed class SecondsDrawer : InspectorDrawer
{
    public override bool Supports(MemberInfo member, Type type) =>
        type == typeof(float) && member?.Name == "seconds";

    public override VisualElement Create(
        InspectionContext context, Func<VisualElement> next)
    {
        var row = next();
        row.tooltip = "Duration in seconds";
        return row;
    }
}
```

`Order` controls the sequence of matching drawers. Call `next()` to use the next drawer or Unity's field. `AttributeDrawer<T>` matches a specific attribute. `InspectorProcessor.Process` runs on the resulting control. Add `[ShowDrawerChain]` to inspect the chain on one field.

`InspectionContext` exposes Member, Label, Path, ValueType, Targets, Mixed, Property, Owner and Read. For a replacement field, call `context.Set(i => value, "Change duration")`. When applying relative changes read each target with `context.Read(i)`. Use `Track(element, callback)` to update the control while attached.

Drawer instances can be shared across inspectors. Store state on the VisualElement or in its callbacks. Collection rows may have no Member. For reflected values Property may be null.

### Writing a validator

Move a reusable rule into an attribute and a matching editor validator. Put the attribute in a runtime assembly. The validator belongs in an Editor assembly that references the first assembly, Unispect and Unispect.Editor. The example uses a compilation guard so it can also live in a single regular script in a project without asmdefs.

```csharp
using Unispect;

[System.Diagnostics.Conditional("UNITY_EDITOR")]
public sealed class PositiveAttribute : ValidationAttribute { }

#if UNITY_EDITOR
public sealed class PositiveValidator
    : Unispect.Editor.AttributeValidator<PositiveAttribute>
{
    public override ValidationResult Validate(
        Unispect.Editor.ValidationContext context,
        PositiveAttribute attribute)
    {
        if (context.Value is not int value)
            return ValidationResult.Error("Positive requires an int.");

        return value > 0
            ? ValidationResult.Valid
            : new ValidationResult(attribute.Message ?? "Use a positive value.",
                attribute.Severity);
    }
}
#endif
```

Apply `[Positive]` to an int and set it to zero. The same issue appears in Inspector and Validator. Use `ValidationContext.Target` for the Unity owner and `Owner` for the object that declares a nested field. `Path` identifies the exact location.

For a cross-field check derive from `ObjectValidator<T>` and implement `ValidationResult Validate(T target)`. Use a specific Unity object type. A validator should be deterministic and should not retain references to preview scenes. Return `ValidationResult.Valid` for valid data.

## Unity 6.7 and maintenance

Review lifecycle assumptions, migrate existing inspectors and run the test suite.

### Static state and Play Mode

A project can enter Play Mode without reloading the domain or scene. Decide which values belong to the current session. Unity 6.7 provides cleanup attributes in Unity.Scripting.LifecycleManagement. Use a partial class for generated cleanup.

```csharp
using Unity.Scripting.LifecycleManagement;

public static partial class PreviewState
{
    [AutoStaticsCleanup] public static int transientCount;

    [NoAutoStaticsCleanup] public static int retainedCount;
}
```

With both reloads disabled, assign nonzero values before entering Play Mode. The first field returns to its initial value. The second keeps the value in the same loaded code. Neither field is a substitute for saved project data.

Unispect ties subscriptions to panel attachment, handles mode changes and releases caches on code unload. Metadata and accessors are cached. Normal inspectors refresh in response to edits, Undo, binding changes and mode switches. Activity timers run while an action is active.

For a new extension, detach events and release editor resources on teardown. Clear static references to objects from a previous play session. Use explicit cleanup for resources with a dedicated owner.

### Migrating a project

1. Create a version-control checkpoint and inventory uses of TriInspector, custom drawers, editor base classes and validators. Review dependencies in every asmdef.
2. Install Unispect and update references to `Unispect` and `Unispect.Editor`. Replace the namespace in scripts and check attribute constructors. For example, use `[DrawWithUnispect]` and `UnispectEditor`. Migrate extensions to the public APIs in the Editor extensions section.
3. Preserve field names, types and Unity asset GUIDs. Use `FormerlySerializedAs` when a serialized field must be renamed. Inspect old dictionary wrappers and convert data explicitly before moving to Unity’s native representation.
4. Remove Tri Inspector after the migration. Remove its Localization stub only when no other dependency needs it. Keep the project's actual localization system.
5. Compile and compare representative prefabs, ScriptableObjects and mixed selections. Run the validator, try Undo on a copy and reopen the saved data. Check both Play Mode transitions with the project's reload settings.

Unispect is an independent implementation. Constructors, extension points and editor class names differ. Existing custom editors may need an explicit call to `UnispectInspector.Create`.

### Tests and troubleshooting

Install Unity Test Framework and add `com.codomaster.unispect` to the top-level testables array in Packages/manifest.json. Keep your other entries. Run the Unispect.Editor.Tests assembly in Edit Mode. To test a project with its editor closed, use the Unity CLI from the project root.

```sh
unity test . --mode EditMode --filter Unispect --output TestResults.xml --json
```

Verify that the report contains tests and no failures. When the editor is open with Unity Pipeline, use `unity command test run --mode editor --filter Unispect.Editor.Tests --filter-type Assembly --json`.

- If the inspector looks unchanged, check for a higher-priority custom editor and confirm that the target assembly references Unispect.
- For a missing dictionary, verify `[SerializeField]`, a supported key and value type and the Unity version. For a disabled dictionary, select one target.
- For a disabled action, check conditions on all owners, the parameter types and any operation already running.
- For a stale calculated property, call `UnispectInspector.Refresh` after external changes. Keep frequently read getters fast and free of side effects.
