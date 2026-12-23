# Unispect

Build Unity inspectors with C# attributes and UI Toolkit. Find a duplicate ID across hundreds of rows, compare two selected assets, preview a change of managed reference type or review fixes across a project.

**Unity 6.7+** · [OpenUPM](https://openupm.com/packages/com.codomaster.unispect/) · [Notion documentation](https://app.notion.com/p/mashabela/Unispect-43fb35befbee801bb5eae94d1cd3d6a9) · [Changelog](https://github.com/KurbanismailovZaur/Unispect/blob/v1.0.0/CHANGELOG.md) · [MIT license](https://github.com/KurbanismailovZaur/Unispect/blob/v1.0.0/LICENSE.md)

![An editable catalog with two selected rows, a duplicate ID and copy actions](https://raw.githubusercontent.com/KurbanismailovZaur/Unispect/v1.0.0/Documentation~/Images/Tables.png)

## Documentation

| Language | Notion (workspace access) | Public guide and API |
| --- | --- | --- |
| English | [Unispect 1.0.0](https://app.notion.com/p/Unispect-English-43fb35befbee8129bb30fe1ca9efe6d8) | [English guide](https://github.com/KurbanismailovZaur/Unispect/blob/v1.0.0/Documentation~/Guide.en.md) |
| Русский | [Unispect 1.0.0](https://app.notion.com/p/Unispect-43fb35befbee81da9c11c492cf5e66e7) | [Руководство на русском](https://github.com/KurbanismailovZaur/Unispect/blob/v1.0.0/Documentation~/Guide.ru.md) |

## Install

```sh
openupm add com.codomaster.unispect@1.0.0
```

You can also install from `https://github.com/KurbanismailovZaur/Unispect.git#v1.0.0` in Package Manager. For projects with assembly definitions, reference `Unispect` in your scripts and `Unispect.Editor` in editor extensions.

Open **Tools → Unispect → Examples** to try seven interactive examples. Use **View code** to inspect the source and **Reset** to start over.

## First inspector

Save this as `Weapon.cs`, then use **Assets → Create → Game → Weapon**.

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

Enable Burst and repeat an effect to see the issue on its row. Select two weapons to check mixed values. The conditional field becomes editable when both targets allow it.

## Collections and actions

- Sort tables without reordering assets. Search nested values, filter invalid rows, copy a selection and work across pages.
- Use `[SerializeField]` even on public dictionaries in Unity 6.7. Unispect flags duplicate and null keys that Unity ignores. Edit dictionaries one object at a time.
- Review preserved and discarded fields before switching a `[SerializeReference]` type. Keep a backup when recovering a missing type. Complex nested data can require manual migration.
- Add a `CancellationToken` or `IProgress<float>` parameter to an async button for cooperative cancellation and progress.

## Validation

Open **Tools → Unispect → Validator**, choose a scope and select **Scan**. Navigate to a field or preview a batch of fixes. One Undo reverts the serialized target changes recorded by the batch. Save the changes yourself when satisfied.

![Project validation with filters, navigation and repair actions](https://raw.githubusercontent.com/KurbanismailovZaur/Unispect/v1.0.0/Documentation~/Images/Validator.png)

With Unity Pipeline 1.0.0 or later and the editor running, check a project without applying fixes.

```sh
unity command unispect validate --scope project --root Assets --json
```

Treat a nonzero exit, a missing report or `valid: false` as a failed check. For CI, supply changed paths explicitly. The editor's change history is session-local.

## Tests

Install Unity Test Framework and add `com.codomaster.unispect` to the project's `testables` array. Run **Unispect.Editor.Tests** in Edit Mode.

Unispect is an independent implementation inspired by [Tri Inspector](https://github.com/codewriter-packages/Tri-Inspector). It requires no Tri Inspector, Localization or external serialization package.
