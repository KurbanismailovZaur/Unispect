# Unispect 1.0.0 для Unity 6.7

[Обзор](../README.md) · [English](Guide.en.md) · [Версия в Notion](https://app.notion.com/p/Unispect-43fb35befbee81da9c11c492cf5e66e7)

В примерах с отдельными полями и методами поместите код внутрь класса MonoBehaviour или ScriptableObject. Подключите пространства имён `UnityEngine` и `Unispect`. Расширения редактора храните в отдельной редакторской сборке.

- [Начало работы](#начало-работы)
- [Устройство инспектора](#устройство-инспектора)
- [Элементы управления и превью](#элементы-управления-и-превью)
- [Коллекции](#коллекции)
- [Управляемые ссылки](#управляемые-ссылки)
- [Действия в инспекторе](#действия-в-инспекторе)
- [Правила валидации](#правила-валидации)
- [Валидатор проекта](#валидатор-проекта)
- [Расширения редактора](#расширения-редактора)
- [Unity 6.7 и сопровождение](#unity-67-и-сопровождение)

## Начало работы

Установите пакет, создайте первый инспектор и разберите семь работающих примеров в Unity.

### Установка и сборки

Для Unispect 1.0.0 нужна Unity 6.7 (6000.7) или новее. Если установлен OpenUPM CLI, выполните команду в папке проекта.

```sh
openupm add com.codomaster.unispect@1.0.0
```

Для установки из Git откройте Window → Package Management → Package Manager, выберите Install package from git URL и введите `https://github.com/KurbanismailovZaur/Unispect.git#v1.0.0`. В одном проекте достаточно одного способа установки.

Подключите `using Unispect;`. Если используете asmdef, добавьте ссылку на `Unispect`. Для расширений редактора нужна также ссылка на `Unispect.Editor` в сборке только для Editor.

Unity поставляет встроенные модули UI Elements, JSON Serialize и IMGUI. Инспектор, валидатор и примеры работают на UI Toolkit. Зависимости от Localization нет. Для команды CLI дополнительно нужен Unity Pipeline.

Откройте Tools → Unispect → Examples. Если меню отсутствует, проверьте ошибки компиляции и версию редактора.

### Первый инспектор

Сохраните файл `Weapon.cs` вне папки Editor. Атрибуты описывают интерфейс, а Unity хранит ассет и сериализует его поля.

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

Создайте ассет через Assets → Create → Game → Weapon. Пустое поле `id` покажет ошибку. Введите `bow`, чтобы её убрать.

Включите Burst, укажите одинаковые эффекты и найдите строку с ошибкой. Измените Damage, нажмите Reset damage и подтвердите действие. Undo вернёт прежнее значение.

Условия видимости управляют интерфейсом. При проверке ассета правила продолжают действовать и для скрытых полей.

### Интерактивные примеры

Откройте Tools → Unispect → Examples. Каждая страница создаёт временный ScriptableObject. При переходе между страницами и по кнопке Reset пример сбрасывается. View code открывает исходник.

- В Inspector выберите Healer и выключите Dash. Поле Healing станет доступным, а Cooldown исчезнет. Найдите `short dash`, чтобы открыть вкладку Notes.
- В Tables нажмите Power, найдите `lumen` и включите Errors. Из двух совпадений останется повторяющаяся строка.
- В Dictionaries измените цену и попробуйте повторить SKU.
- В References замените Frost на Spark. Перед применением просмотрите список переносимых и теряемых полей.
- В Buttons прибавьте число, остановите запущенную задачу и отмените действие с подтверждением.
- В Validation обнулите цену и уберите повторяющийся ID.
- В Previews выберите текстуру и рассмотрите меш.

![Инспектор с группами, ползунками и вкладками](Images/Inspector.png)

## Устройство инспектора

Настройте отображение данных, сгруппируйте поля и проверьте поведение при выборе нескольких объектов.

### Поля, свойства и обработчики

Unity сохраняет сериализуемые поля. Для вычисляемого свойства или временного значения используйте `[ShowInInspector]`. Геттер может вызываться при открытии панели, поиске и проверке объекта. Он не должен изменять данные.

```csharp
[OnValueChanged(nameof(UpdateLabel))]
public int count = 3;

[ShowInInspector, ReadOnly]
public int Cost => count * 5;

[ShowInInspector, DisplayAsString]
public string Status { get; private set; } = "Ready";

private void UpdateLabel(int value) => Status = $"Count {value}";
```

Измените Count с 3 на 4. Значение Cost станет равным 20, статус покажет Count 4. Обработчик возвращает `void`, принимает новое значение или не имеет параметров. Используйте `nameof`, чтобы не потерять связь при переименовании.

`[ReadOnly]` блокирует редактирование. `[DisplayAsString]` выводит значение текстом. `[HideMonoScript]` на классе скрывает поле скрипта. Если свойство равно null, оно останется пустым при открытии инспектора.

Сеттер может изменять связанные данные. Сохранение Unity, переопределения префаба и Undo распространяются на сериализуемую часть объекта. Изменения внешних данных обрабатывайте в своём коде.

### Блоки, сворачиваемые группы и вкладки

Общее имя объединяет поля в группу. Косая черта задаёт вложенность. Если группе нужен заголовок, начальное состояние или переключатель, объявите её на классе.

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

Заголовок Dash меняет `hasDash`. Когда переключатель выключен, содержимое группы недоступно. У вкладок совпадает имя группы и различаются имена страниц.

На самих полях можно указывать `BoxGroup`, `FoldoutGroup`, `HorizontalGroup` и `VerticalGroup`. Для объявления на классе есть `DeclareBoxGroup`, `DeclareFoldoutGroup`, `DeclareHorizontalGroup` и `DeclareVerticalGroup`. Для `DeclareTabGroup` используется `[Group("Details"), Tab("Stats")]`.

`[GroupNext("Movement")]` помещает текущее и следующие поля в Movement до `[UnGroupNext]` или `[GroupNext]`. Явная группа отдельного поля имеет приоритет. `[PropertyOrder(-1)]` перемещает поле ближе к началу в порядке отрисовки.

### Условия и несколько объектов

Условие может читать поле, свойство или метод без аргументов у владельца поля. По умолчанию ожидается `true`. Для сравнения с другим значением укажите второй аргумент.

```csharp
public enum Role { Scout, Healer }

[EnumToggleButtons] public Role role;
public bool advanced;
[EnableIf(nameof(role), Role.Healer)] public int healing = 10;
[ShowIf(nameof(advanced))] public float cooldown;
[ShowInPlayMode, ReadOnly] public float remaining;
```

Выберите Scout и Healer в любом порядке. Healing останется на экране, но будет заблокирован, поскольку условие разрешает изменение только у одного объекта. При разных значениях Advanced та же защита сработает для Cooldown. Если все объекты скрывают поле, оно исчезает.

Для обратного условия используйте `HideIf` и `DisableIf`. Для режима запуска есть `ShowInPlayMode`, `HideInPlayMode`, `EnableInPlayMode` и `DisableInPlayMode`. Для режима редактирования доступны соответствующие варианты с окончанием `InEditMode`.

Когда источник условия отсутствует, поле блокируется, а валидатор сообщает об ошибке настройки. При разных значениях обратите внимание на индикатор смешанного выбора, прежде чем менять все объекты одновременно.

### Подписи, единицы и подсказки

Оставьте значение в исходных единицах. Подпись, обозначение единицы и цвет меняют отображение. В подсказке объясните, на что влияет настройка.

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

Установите Interval в ноль. Над Notes появится предупреждение. `[HideLabel]` убирает подпись. `[GUIColor]` принимает HTML-цвет, числовые компоненты или имя члена вида `"$Tint"`, возвращающего Color.

Для динамического текста подписи или подсказки используйте префикс `$`, например `[LabelText("$Caption")]`. Обычная строка в префиксе не нуждается. `InfoBox` показывает подсказку. Условия, которые должны попасть в отчёт, задавайте правилами валидации.

### Поиск и переход к полю

Строка Search inspector ищет по имени и подписи поля, заголовку группы и значению без учёта регистра. Объекты Unity находятся по имени. Подходящие группы и вкладки раскрываются.

В Examples → Inspector введите `short dash`. Откроется вкладка Notes с нужным текстом. Очистите запрос, чтобы вернуться к прежнему виду. В Tables запрос `lumen` покажет обе записи с таким ID.

В больших таблицах поиск ждёт короткой паузы между нажатиями. Строка Filter rows уточняет общий запрос. Если строка пропала, проверьте оба фильтра.

В Tools → Unispect → Validator нажмите Open или дважды щёлкните по сообщению. Инспектор очистит поиск, откроет нужную группу и найдёт строку даже на другой странице. Снимите закрепление Inspector. В пользовательском редакторе для перехода к полям должна присутствовать панель Unispect.

## Элементы управления и превью

Выберите способ ввода значения и покажите связанные с ним данные.

### Ползунки, диапазоны и перечисления

Для int и float подходит `Slider`. Границы можно задать числами или взять из других полей и свойств. `MinMaxSlider` редактирует пару чисел в Vector2 или Vector2Int.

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

Измените Max Speed на 8. Ползунок учтёт новую границу. Для нескольких объектов доступен общий интервал допустимых значений. Если ограничение важно и для импортируемых данных, добавьте правило валидации.

`EnumToggleButtons` выводит кнопки для значений перечисления. В узком инспекторе удобнее короткие названия.

### Списки значений и ассетов

Используйте `Dropdown` для значений из кода. Для выбора ассета из проекта подходит `AssetDropdown`.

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

Выбор North harbor записывает ID `harbor`. Источник может вернуть массив или другую последовательность совместимых значений. В длинных списках есть поиск. Чтобы скрыть строку поиска, задайте `Searchable = false`. При выборе нескольких объектов остаются общие варианты.

AssetDropdown использует фильтр AssetDatabase и необязательные папки поиска. Пути и слабые ссылки кэшируются до изменения проекта. Для собственной подписи переопределите `AssetDropdownAttribute.GetDisplayName`. Атрибут `[Required]` или настройка `AllowNone = false` убирает пустой вариант.

### Сцены, теги, слои, шейдеры и анимация

Эти поля предлагают имена, которые уже есть в проекте. Если у двух сцен совпадают имена, храните полный путь.

```csharp
[Scene(BuildOnly = true, StorePath = true)] public string scenePath;
[Tag] public string targetTag = "Player";
[Layer] public int layer;

public Animator animator;
[AnimatorParameter(nameof(animator))] public string trigger;

public Material material;
[MaterialProperty(nameof(material))] public string colorProperty;
```

По умолчанию строка хранит имя сцены. Целое число хранит индекс среди включённых в сборку сцен. В редакторской сборке можно использовать SceneAsset. Для слоя подходят имя или индекс.

Назначьте контроллер Animator или материал перед открытием зависимого списка. В строку записывается имя параметра или свойства, в int записывается хеш или ID. Для хранения между запусками используйте имена, особенно для свойств шейдера.

### Вложенные поля, ассеты и превью мешей

Небольшую сериализуемую структуру можно разместить в одной строке через `InlineProperty`. Атрибут `InlineEditor` позволяет изменить связанный ScriptableObject или MonoBehaviour на месте. Один и тот же объект могут использовать несколько владельцев.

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

Раскройте Details для редактирования связанного объекта. Циклическая ссылка останавливается на уже показанном объекте. При разных ссылках выберите один объект.

Перетаскивайте мышь для поворота меша, используйте колесо для масштабирования и двойной щелчок для сброса камеры. Для отрисовки нужно графическое устройство. Пустое поле меша или текстуры остаётся доступным.

## Коллекции

Просматривайте и редактируйте большие наборы данных с сохранением исходных индексов и значений каждого объекта.

### Списки, массивы и размер страницы

Используйте `ListDrawerSettings`, когда каждому элементу нужен полноценный инспектор. Подпись можно взять из поля элемента. Это помогает найти нужную строку в свёрнутом списке.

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

По умолчанию страница содержит 20 строк. Допустимый размер от 1 до 500. Внизу можно изменить номер страницы и число строк. Визуальные элементы создаются только для текущей страницы.

`Expanded` задаёт начальное состояние. `AlwaysExpanded` убирает сворачивание. За доступные действия отвечают `ShowIndex`, `HideSize`, `HideAddButton`, `HideRemoveButton` и `Draggable`. `HideArraySize` дублирует `HideSize`.

При выборе нескольких объектов редактируются строки, которые есть у всех. При добавлении элемента в [1, 2] и [9, 8] у каждого массива сохраняется своя последовательность. Дополнительные строки более длинного списка остаются на своём объекте.

### TableList и TableColumn

В каталоге проще сравнивать записи, если каждое свойство занимает свой столбец. `Unique` находит повторяющиеся ID. Номер строки указывает на позицию в исходном списке.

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

Первое нажатие на заголовок сортирует по возрастанию, второе по убыванию, третье возвращает исходный порядок. Сортировка меняет представление. Перетаскивание строк в исходном порядке без фильтра меняет данные.

Чтобы задать состав и порядок столбцов, используйте `[TableList(nameof(Item.id), nameof(Item.price))]`. Щёлкните правой кнопкой слева от строки и выберите Show full row, чтобы увидеть поля, скрытые в таблице. В узком окне ячейки могут располагаться вертикально.

Поиск учитывает содержимое, включая вложенные поля и имена объектов. Включите Errors, чтобы оставить только ошибочные строки. В коротких списках поиск открывает кнопка Filter. Для фильтрации при открытии задайте `ShowOnlyInvalid = true`.

![Таблица с двумя выбранными строками и повторяющимся ID](Images/Tables.png)

### Выбор, копирование и перемещение строк

Выберите строки флажками слева. Shift расширяет диапазон. Флажок в заголовке выбирает текущую страницу. All выбирает все совпадения на всех страницах. Clear снимает выделение.

- Copy помещает данные в буфер строк Unispect. Paste добавляет совместимые записи в конец.
- Duplicate дублирует выбранные элементы внутри коллекции. Remove удаляет их. Сначала проверьте число выделенных строк.
- Когда фокус находится в области номеров строк или на панели действий, работают Ctrl или Cmd с A, C, V и D. Delete удаляет строки. В текстовых полях сохраняются обычные сочетания клавиш.
- Перетаскивайте строки за маркер в исходном порядке. Сначала сбросьте поиск и сортировку. Через контекстное меню можно переместить строки в начало или конец.

При выборе нескольких объектов буфер хранит данные каждого объекта отдельно и проверяет владельцев перед вставкой. Буфер временный. Он очищается при входе в Play Mode и выгрузке кода. Для Undo у данных, доступных через отражение, должно быть сериализуемое хранилище.

### Словари Unity 6.7

Пометьте поле Dictionary атрибутом `[SerializeField]`, даже если поле публичное. В Unity 6.7 без него словарь пропускается при сериализации. Для фильтров и собственных заголовков используйте `DictionaryDrawerSettings`.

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

Unity может сохранить строки с повторяющимися или пустыми ключами в сериализованных данных и пропустить их в рабочем словаре. Инспектор отмечает такие строки. Измените или удалите неверный ключ, сохраните ассет, откройте его заново и проверьте размер. Фильтр Errors помогает найти пропущенные строки.

`KeyWidth` задаёт долю ширины от 0,1 до 0,9. Для встроенной раскладки Unity укажите `[DictionaryDisplay]` без `DictionaryDrawerSettings`.

При изменении словаря через отражение сохраняется исходный компаратор. Во втором примере временный словарь сравнивает ключи без учёта регистра. Словари редактируются по одному объекту, поскольку одинаковые номера строк могут соответствовать разным ключам.

![Словарь с повторяющимся ключом](Images/Dictionary.png)

## Управляемые ссылки

Выберите тип SerializeReference и заранее проверьте, какие данные удастся перенести.

### TypeFilter и TypeMenu

В одном поле SerializeReference можно хранить разные реализации. Передайте последовательность типов через `TypeFilter`. Атрибут `TypeMenu` задаёт категорию и подпись. Последняя часть пути становится названием в списке.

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

Для выбора подходят конкретные сериализуемые необобщённые классы с конструктором без параметров. Результат должен быть совместим с объявленным типом. Для UnityEngine.Object используйте обычные поля объектов.

Меню ищет по подписи, категории, имени класса, пространству имён и сборке. При выборе нескольких владельцев доступны типы, разрешённые каждым фильтром. Перед применением фильтры проверяются повторно. Чтобы оставить только редактирование текущего экземпляра, добавьте `[HideReferencePicker]`.

### Перенос полей при смене типа

Выберите Tools → Unispect → Examples → References и откройте меню типа Skill. Выберите Spark. При включённом Keep compatible fields сохранится `damage = 18`. В Discard попадёт `freezeTime`. Новое поле `jumps` получит начальное значение 2.

Предпросмотр сопоставляет имена и совместимые типы. Для переименованного поля используйте `FormerlySerializedAs` от Unity. Например, замените поле урона в Spark следующим объявлением.

```csharp
[UnityEngine.Serialization.FormerlySerializedAs("damage")]
public int power = 8;
```

Проверьте Keep и Discard для каждой выбранной цели. Отключите Keep compatible fields, если хотите начать с исходных значений нового типа. Экземпляр создаётся при применении. Если исходный объект изменился при открытом меню, откройте меню заново и проверьте новый предпросмотр.

Для сериализованных данных доступен Undo. Если на старый экземпляр ссылаются другие поля, проверьте и их после замены.

### Восстановление отсутствующего типа

После переименования класса или сборки ассет может потерять тип. Перед сохранением оставьте копию в системе контроля версий и нажмите Copy data в панели потерянного типа. Валидатор также покажет ошибку `ManagedReference`.

1. Если класс существует под новым именем, нажмите MovedFrom. Поместите скопированный атрибут на новый класс, скомпилируйте и заново откройте неизменённый ассет. Этот путь предпочтителен для вложенных графов.
2. Для ручной замены выберите один объект. Если Unity не связывает ID с полем, сверьте исходные класс, сборку, ID и данные с ассетом. В панели появятся потерянные записи объекта для явного выбора.
3. Нажмите Recover, выберите новый тип и проверьте список полей. Можно восстановить простые значения, некоторые векторы и цвета, а также доступные ссылки на ассеты. Вложенные блоки и массивы могут потребовать ручной миграции.
4. Если предпросмотр сообщает о потерях, проверьте резервную копию перед подтверждением. Сохраните копию, загрузите её заново и повторите валидацию. Проверьте все поля, использовавшие старую ссылку.

Unispect оставляет запись при неоднозначности, если данные могут относиться к другому пустому полю. Автоматической очистки всех потерянных типов объекта нет.

## Действия в инспекторе

Вызовите метод с параметрами, запросите подтверждение или покажите ход выполнения асинхронной задачи.

### Кнопки, параметры и подтверждение

Короткое действие можно расположить рядом с полем через `InlineButton`. Атрибут `Button` на методе создаёт отдельную кнопку. Если указать текст подтверждения, перед вызовом появятся Run и Cancel.

```csharp
[InlineButton(nameof(Increment), "+ 1")]
public int count = 3;

private void Increment() => count++;

[Button("Add")]
private void Add(int amount = 5) => count += amount;

[Button("Clear count", Confirm = "Set the counter to zero?")]
private void ClearCount() => count = 0;
```

Нажмите Add с параметром по умолчанию. Счётчик вырастет с 3 до 8. Нажмите Clear count и отмените действие клавишей Escape. Останется 8.

Поддерживаются обычные числовые типы, строки, перечисления, объекты Unity, векторы, цвета, допускающие null значимые типы и одномерные массивы поддерживаемых элементов. Необязательные параметры получают начальные значения из сигнатуры. Неподдерживаемая сигнатура блокирует действие и вызывает сообщение о настройке.

Метод экземпляра вызывается для каждого выбранного владельца. Статический метод вызывается один раз. Undo охватывает синхронные изменения сериализуемых данных целей. Для изменений после await, внешних файлов и других объектов организуйте запись Undo и сохранение в самом методе.

### Прогресс, отмена и повторное нажатие

Верните Task или тип с поддержкой await, например Awaitable из Unity. Параметр `CancellationToken` добавляет кнопку Stop. Параметр `IProgress<float>` добавляет индикатор прогресса. Оба аргумента передаёт Unispect.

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

Передавайте значения от 0 до 1. Если метод выполняется на нескольких объектах, индикатор показывает среднюю долю завершения. Без параметра прогресса кнопка показывает прошедшее время.

Действие остаётся заблокированным во всех инспекторах с пересекающимися целями, пока задача выполняется. Stop запрашивает отмену. Метод должен проверять токен. При выходе из режима также запрашивается отмена. Перед изменением данных после await проверьте, что владелец ещё существует.

Исключения выводятся рядом с кнопкой. Избегайте async void и корутин. Инспектору важно отследить завершение задачи, чтобы разблокировать кнопку и показать ошибку.

## Правила валидации

Покажите ошибку рядом с полем и предложите исправление, когда правильное значение известно.

### Обязательные поля, пути и ссылки на ассеты

Атрибут `Required` находит пустые ссылки и строки без содержимого. Уровень важности определяет, как валидатор обработает результат. Свой текст помогает объяснить, что именно нужно исправить.

```csharp
[Required("Assign a source texture."), AssetsOnly]
public Texture2D texture;

[SceneObjectsOnly] public Transform spawnPoint;

[PathExists(Severity = ValidationSeverity.Warning)]
public string exportFolder = "Assets";
```

`AssetsOnly` разрешает постоянные ассеты Unity. `SceneObjectsOnly` проверяет объекты сцены и их компоненты. Оба правила поддерживают коллекции объектов Unity. Для обязательной одиночной ссылки добавьте `Required`.

`PathExists` принимает существующий файл или каталог. Относительный путь отсчитывается от корня проекта. Для общих данных используйте путь внутри проекта, чтобы проверка работала и на другом компьютере.

Доступны `ValidationSeverity.Error`, `Warning` и `Info`. Ошибка делает результат неуспешным. В строгом режиме к этому приводят и предупреждения. Неверная сигнатура атрибута попадает в отчёт как ошибка настройки.

![Сообщения и действия исправления рядом с полями](Images/Validation.png)

### Unique, NotEmpty и размер коллекции

Используйте `Unique` для массива, списка или словаря. Чтобы сравнить одно поле элементов, укажите его имя.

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

Последний тег повторяет элемент с индексом 0. Исправьте одно вхождение, и ошибка исчезнет. Номера строк и пути сериализованных элементов начинаются с нуля даже после сортировки.

`NotEmpty` отклоняет null, пустые коллекции и строки из одних пробелов. `MinCount` и `MaxCount` ограничивают число элементов или длину строки. Отрицательная граница или минимум выше максимума считаются ошибкой настройки.

Для словаря `Unique` сравнивает значения. Повторяющиеся и пустые ключи, которые Unity пропускает, учитываются отдельно. Валидатор не перезаписывает ключи при исправлениях.

### Поиск недостающего компонента

Примените RequiredGet к изменяемому полю компонента, массиву или списку внутри MonoBehaviour. При проверке валидатор только предлагает назначение.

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

Добавьте к турели два дочерних объекта и оставьте Mounts пустым. Проверьте предлагаемое назначение. По умолчанию `IncludeSelf` включён. Для поиска у родителей используйте `InParents`. Повторяющиеся компоненты отбрасываются. Одиночное поле получает первое совпадение.

Именованный источник должен вернуть совместимое значение. Для другой логики `[Required(FixAction = nameof(ResetPivot), FixLabel = "Use root")]` может вызвать метод, который присвоит или вернёт новое значение. Если кандидата нет, значение нужно выбрать вручную.

### ValidateInput и исправления

Используйте метод для проверки связи между полями. До применения исправления пользовательский валидатор должен только читать данные.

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

Начальное значение Stock равно 25. Нажмите Use capacity, чтобы получить 20. Уменьшение Capacity повторно запустит зависимую проверку. Undo восстанавливает прежнее сериализованное состояние.

Метод принимает значение поля или вызывается без параметров. Допустимые результаты — bool, строка с описанием проблемы или `ValidationResult`. Значение true или пустая строка означают успех. Для менее серьёзных сообщений есть `Warning` и `Info`.

Отсутствующий метод, неверная сигнатура и исключение становятся отдельными результатами. Остальные поля продолжают проверяться. Ограничьте действие исправления его объектом. Валидатор проверяет актуальность результата до применения и повторяет проверку после.

## Валидатор проекта

Выберите область проверки, изучите сообщения и проверьте результат исправления.

### Выбор области проверки

Откройте Tools → Unispect → Validator. Выберите область и нажмите Scan. Для первой проверки выделите один конфиг и выберите Selection.

- Selection проверяет выбранные ассеты, папки или иерархии GameObject. В контекстном меню Hierarchy есть Unispect → Validate hierarchy.
- Open Scenes проверяет загруженные сцены и открытый префаб. Метки Hierarchy показывают число проблем на объектах. Нажмите метку для перехода к первому результату.
- Assets проверяет ассеты ScriptableObject и вложенные ассеты. Пользовательские валидаторы конкретных типов могут добавить к проверке другие виды ассетов.
- Prefabs и Scenes ограничивают область префабами и сценами. Учитываются и неактивные объекты.
- Project объединяет проверку ассетов, префабов и сцен внутри Root. Проверяются GameObject, потерянные скрипты, MonoBehaviour и дополнительные типы компонентов с собственными правилами.
- Changed использует пути, изменённые в текущем сеансе редактирования. Вход в Play Mode и выход из него очищают историю. Для воспроизводимой проверки в CI передайте пути явно.

Строка состояния показывает число проверенных объектов и показанных сообщений. Один файл может содержать несколько объектов, а один объект может иметь несколько ошибок. Если проверка прошла успешно, но проверено ноль объектов, уточните область и исключения.

![Результаты проверки и фильтры проекта](Images/Validator.png)

### Живые проверки, пути и исключения

Включите Live для повторной проверки изменений при открытом окне. При изменении файла новые результаты заменяют предыдущие для этого файла. Смена выделения или открытых сцен может повторно запустить всю проверку выбранной области.

В Paths & exclusions укажите Root, например `Assets/GameData`. Разделяйте пути в Exclude точкой с запятой, например `Assets/Vendor;Assets/GameData/Old.asset`. Пункт контекстного меню Exclude file добавляет файл к исключениям этого окна.

В Filter results ищите по объекту, пути, сообщению, правилу или типу. Флажки уровней и Fixable меняют список на экране. Export JSON записывает весь текущий отчёт.

Щёлкните правой кнопкой по предупреждению сохранённого объекта и выберите Ignore this warning in project. Вернуть предупреждение можно в Paths & exclusions → Ignored warnings in this project через Restore. Учитываются GlobalObjectId, тип объекта, путь, правило, порядковый номер и сообщение. Изменённый текст и ошибки останутся видимыми.

Общие исключения проекта сохраняются в `ProjectSettings/UnispectWarnings.asset`. Перед коммитом проверьте этот файл. Инспектор, окно и CI используют один список. У несохранённых объектов сначала должен появиться постоянный идентификатор.

### Предпросмотр и отмена исправлений

1. Запустите Scan и включите Fixable. При необходимости сузьте результаты по папке или правилу.
2. Для одного результата выберите Fix, для видимого набора — Preview fixes. Проверьте предлагаемые действия и их цели. Предпросмотр перечисляет названия исправлений. Код пользовательского исправления запускается по Apply.
3. Снимите ненужные флажки и нажмите Apply. Устаревший результат, недоступная для записи цель или уже устранённая ошибка могут быть пропущены. Сверьте число применённых и пропущенных исправлений.
4. Проверьте обновлённый отчёт. Одно действие Undo отменяет записанные сериализованные изменения пакета исправлений. Сохраните нужные ассеты и сцены сами после проверки.

Для проверки закрытых сцен используются временные сцены предпросмотра, которые затем закрываются. При переходе к ошибке или исправлении сцена может открыться в режиме Additive. Проверьте её перед сохранением. Во время Play Mode исправления недоступны.

Делайте исправления небольшими и предсказуемыми. При исключении или сохранении прежней ошибки валидатор откатывает записанные изменения объекта. Изменения других объектов, сетевые операции и запись файлов требуют отдельной обработки.

![Четыре исправления перед применением](Images/Repairs.png)

### API редактора и отчёты JSON

Поместите пример в редакторскую сборку со ссылкой на `Unispect.Editor`. Вызывайте API в главном потоке Unity. Асинхронный вариант делает паузы между группами объектов, чтобы редактор мог обрабатывать ввод.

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

Синхронный вариант — `UnispectValidator.Scan(options)`. Для одного объекта используйте `Check(target)`. Передавайте `Check(target, "stock")`, только если изменилась эта ветвь. Динамические правила выполняются снова, а неизменённые ветви могут использовать кэш. Для одного доступного для редактирования объекта вызовите `TryFix(issue, out string error)`.

`ValidationReport.Valid` равен true только для Passed. Invalid означает ошибки или предупреждения в строгом режиме. Failed сообщает о проблеме при сканировании. Cancelled означает незавершённую проверку. Перечисление файлов и проверка одного большого объекта могут занять больше времени, чем бюджет кадра.

JSON содержит `status`, `valid`, `objects`, `errors`, `warnings`, `info` и `issues`. Для каждого результата записываются пути ассета и объекта, доступный GlobalObjectId, тип, путь поля, правило, уровень, сообщение и название доступного исправления.

### Unity CLI и непрерывная интеграция

Установите `com.unity.pipeline` версии 1.0.0 или новее и откройте нужный проект в редакторе Unity. Выполняйте команды из папки проекта. Замените пути в примерах на существующие пути своего проекта.

```sh
unity status --json
unity command unispect validate --scope project --root Assets --json
unity command unispect validate --scope changed --paths "Assets/Data/A.asset;Assets/Data/B.asset" --json
unity command unispect validate --scope prefabs --exclude Assets/Vendor --fail-on-warnings --json
```

Параметр области принимает `project`, `assets`, `prefabs`, `scenes`, `open-scenes`, `selection` и `changed`. Для одного сохранённого объекта передайте в `--global-id` его полный идентификатор из предыдущего отчёта. Этот параметр несовместим с `--paths`, selection и open-scenes.

Команда только читает данные. Успешная проверка возвращает ноль. Считайте ненулевой код выхода, отсутствие отчёта и `valid: false` неуспешным шагом CI. Для разбора JSON сохраняйте stdout отдельно от stderr. Исправления автоматически не применяются.

В чистом проекте CI передайте изменённые пути из системы контроля версий. Область Changed знает лишь об изменениях, которые наблюдал текущий редактор.

## Расширения редактора

Встройте панель в собственный редактор, создайте элементы UI Toolkit и добавьте правила проекта.

### Собственные редакторы и окна

Unispect подключает резервные редакторы для MonoBehaviour и ScriptableObject. Явный CustomEditor сохраняет приоритет. Для интеграции унаследуйте редактор от UnispectEditor или верните `UnispectInspector.Create(serializedObject)` из CreateInspectorGUI.

Этот пример создаёт отдельное окно для расчётов. Сохраните его в папке Editor.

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

Откройте Tools → Travel time. Начальный результат равен 16 секундам. Если вы вручную встраиваете панель в EditorWindow, сохраните SerializedObject на время работы окна, добавьте элемент и вызовите `panel.Bind(source)` из UnityEditor.UIElements. Перед освобождением источника вызовите Unbind.

Если внешний инструмент изменил значение в обход сериализованной привязки, вызовите `UnispectInspector.Refresh(root)`. Атрибут `[DrawWithUnity]` делегирует поле стандартному PropertyField. Атрибут `[DrawWithUnispect]` включает раскладку Unispect для вложенного объекта.

### Отрисовщики и обработчики

Отрисовщик может заменить стандартное поле или обернуть его. Добавьте в редакторскую сборку открытый конкретный класс с открытым конструктором без аргументов. После компиляции Unity найдёт его через TypeCache.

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

Свойство `Order` задаёт порядок обработки. Вызовите `next()`, чтобы получить следующий отрисовщик или стандартное поле. `AttributeDrawer<T>` выбирает конкретный атрибут. `InspectorProcessor.Process` получает готовый элемент. Добавьте `[ShowDrawerChain]`, чтобы посмотреть цепочку для отдельного поля.

В `InspectionContext` доступны Member, Label, Path, ValueType, Targets, Mixed, Property, Owner и Read. При создании своего поля вызывайте `context.Set(i => value, "Change duration")`. Для относительных изменений читайте каждую цель через `context.Read(i)`. Обновляйте подключённый элемент через `Track(element, callback)`.

Один отрисовщик может обслуживать несколько инспекторов. Храните состояние в VisualElement или обработчиках. У строки коллекции Member может отсутствовать. У значения, полученного через отражение, Property может быть null.

### Собственный валидатор

Повторяемое правило удобно вынести в атрибут и связанный с ним валидатор. Атрибут поместите в обычную сборку, валидатор — в редакторскую со ссылками на первую сборку, Unispect и Unispect.Editor. В проекте без asmdef пример можно сохранить в одном обычном скрипте благодаря условной компиляции.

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

Назначьте `[Positive]` полю int и задайте ноль. Ошибка появится в Inspector и Validator. `ValidationContext.Target` указывает на корневой объект Unity, `Owner` — на объект с проверяемым полем. `Path` содержит точный путь.

Для проверки нескольких полей унаследуйте класс от `ObjectValidator<T>` и реализуйте `ValidationResult Validate(T target)`. Выберите конкретный тип объекта Unity. Проверка должна давать предсказуемый результат и не должна сохранять ссылки на временные сцены. Для корректных данных верните `ValidationResult.Valid`.

## Unity 6.7 и сопровождение

Проверьте жизненный цикл статических данных, перенесите существующие инспекторы и запустите тесты.

### Статические данные и Play Mode

Проект может входить в Play Mode без перезагрузки домена и сцены. Решите, какие значения относятся только к текущему сеансу. В Unity 6.7 атрибуты очистки доступны в Unity.Scripting.LifecycleManagement. Для генерации очистки используйте partial-класс.

```csharp
using Unity.Scripting.LifecycleManagement;

public static partial class PreviewState
{
    [AutoStaticsCleanup] public static int transientCount;

    [NoAutoStaticsCleanup] public static int retainedCount;
}
```

При отключённых перезагрузках задайте ненулевые значения до входа в Play Mode. Первое поле вернётся к исходному значению. Второе сохранит значение в пределах той же загрузки кода. Оба поля не предназначены для постоянного хранения данных проекта.

Unispect связывает подписки с подключением панели, обрабатывает смену режима и освобождает кэши при выгрузке кода. Метаданные и функции доступа к значениям кэшируются. Обычные инспекторы реагируют на редактирование, Undo, изменение привязки и смену режима. Таймер действия работает во время выполнения задачи.

В своём расширении снимайте подписки и освобождайте ресурсы при закрытии. Очищайте статические ссылки на объекты предыдущего запуска. Для ресурсов с явным владельцем используйте собственную очистку.

### Перенос проекта

1. Зафиксируйте текущее состояние в системе контроля версий. Найдите обращения к TriInspector, собственные отрисовщики, базовые классы редакторов и валидаторы. Проверьте ссылки в asmdef.
2. Установите Unispect и обновите ссылки на `Unispect` и `Unispect.Editor`. Замените пространство имён в скриптах, проверьте конструкторы атрибутов. Например, используйте `[DrawWithUnispect]` и `UnispectEditor`. Перенесите расширения на публичные API из раздела расширений редактора.
3. Сохраните имена полей, типы и GUID ассетов Unity. Для переименования сериализованного поля используйте `FormerlySerializedAs`. Перед переходом к встроенным словарям Unity изучите старые обёртки и явно перенесите данные.
4. Удалите Tri Inspector после переноса. Удаляйте его заглушку Localization, только если она больше никому не нужна. Сохраните рабочую систему локализации проекта.
5. Проверьте компиляцию, типовые префабы, ScriptableObject и смешанное выделение. Запустите валидатор, проверьте Undo на копии и заново откройте сохранённые данные. Проверьте вход и выход из Play Mode с настройками проекта.

Unispect разработан независимо. Конструкторы, API расширений и названия редакторских классов отличаются. Собственным редакторам может потребоваться явный вызов `UnispectInspector.Create`.

### Тесты и диагностика

Установите Unity Test Framework. Добавьте `com.codomaster.unispect` в массив testables верхнего уровня в Packages/manifest.json, сохранив остальные записи. Запустите сборку Unispect.Editor.Tests в Edit Mode. Если редактор проекта закрыт, запустите Unity CLI из корня проекта.

```sh
unity test . --mode EditMode --filter Unispect --output TestResults.xml --json
```

Убедитесь, что в отчёте есть запущенные тесты и нет сбоев. Если открыт редактор с Unity Pipeline, используйте `unity command test run --mode editor --filter Unispect.Editor.Tests --filter-type Assembly --json`.

- Если инспектор выглядит по-прежнему, проверьте приоритет собственного редактора и ссылку на Unispect в сборке.
- Если словаря нет, проверьте `[SerializeField]`, допустимость типов ключа и значения и версию Unity. Если словарь заблокирован, выберите одну цель.
- Если кнопка недоступна, проверьте условия на всех владельцах, типы параметров и уже запущенные операции.
- Если вычисляемое свойство не обновилось, вызовите `UnispectInspector.Refresh` после внешнего изменения. Часто вызываемые геттеры должны быть быстрыми и не иметь побочных эффектов.
