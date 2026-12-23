using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unispect.Editor;
using UnityEngine.UIElements;
using Subject = Unispect.Tests.CollectionSubject;

namespace Unispect.Tests
{
    public sealed class CollectionProjectionTests : CollectionTestBase
    {
        [Test]
        public void TableStopsAtRepeatedCollectionReferences()
        {
            var row = new Subject.Recursive();
            First.Tree.Add(row);
            row.Children.Add(row);
            var model = Inspect(nameof(Subject.Tree));
            var root = CollectionView.Create(model.Node);
            Assert.That(root.Query<Label>().ToList().Any(x => x.text?.StartsWith("Reference to") == true), Is.True);
        }

        [Test]
        public void ReflectedNullRowCannotBePastedIntoAnInlineList()
        {
            First.Temp.Add(null);
            var copied = new CollectionRows(Inspect(nameof(Subject.Temp)), new[] {0});
            Assert.That(copied.CanPaste(Inspect(nameof(Subject.inlineLinks))), Is.False);
            Assert.That(copied.CanPaste(Inspect(nameof(Subject.links))), Is.True);
        }

        [Test]
        public void ManagedRowsCannotBePastedIntoAnInlineList()
        {
            First.links.Add(new Subject.Link());
            var copied = new CollectionRows(Inspect(nameof(Subject.links)), new[] {0});
            var destination = Inspect(nameof(Subject.inlineLinks));
            Assert.That(copied.CanPaste(destination), Is.False);
            Assert.Throws<System.InvalidOperationException>(() => new CollectionEdits(destination).Paste(copied));
            Assert.That(First.inlineLinks, Is.Empty);
        }

        [Test]
        public void InspectorSearchIncludesNestedSystemArrays()
        {
            First.table.Add(new Subject.Item { group = new Subject.Group { labels = new[] { "needle" } } });
            var model = Inspect(nameof(Subject.table));
            Session.Search("needle");
            Assert.That(new CollectionProjection(model).Visible, Is.EqualTo(new[] {0}));
        }

        private CollectionModel Table()
        {
            First.table = new List<Subject.Item>
            {
                new() { title = "West", price = 20 },
                new() { title = "Delta", price = 10 },
                new() { title = "East", price = 10 },
                new() { title = "Harbor", price = 40, group = new Subject.Group
                    { id = 12, numbers = new List<int> { 71, 88 } } }
            };
            return Inspect(nameof(Subject.table));
        }

        [Test]
        public void TableHonoursWidthsLabelsAndHiddenColumns()
        {
            var columns = CollectionColumn.Build(Table());
            Assert.That(columns.Select(c => c.Title), Is.EqualTo(new[] { "Name", "Price" }));
            Assert.That(columns[0].Width, Is.EqualTo(144));
            Assert.That(columns[0].CanSort, Is.True);
        }

        [Test]
        public void StableSortIsOnlyAProjectionAndCyclesBackToSourceOrder()
        {
            var model = Table();
            var view = new CollectionProjection(model);
            var price = CollectionColumn.Build(model)[1];
            view.Sort(price);
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(view.CanMove, Is.False);
            view.Page = 1;
            Assert.That(view.Visible, Is.EqualTo(new[] { 0, 3 }));
            view.Sort(price);
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 3, 0 }));
            view.Sort(price);
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(view.CanMove, Is.True);
            Assert.That(First.table.Select(x => x.price), Is.EqualTo(new[] { 20, 10, 10, 40 }));
        }

        [Test]
        public void ShiftSelectionUsesDisplayedOrderAcrossPages()
        {
            var model = Table();
            var view = new CollectionProjection(model);
            view.Sort(CollectionColumn.Build(model)[1]);
            view.Refresh();
            var selection = new CollectionSelection();
            selection.Change(view, 1, true, false);
            view.Page = 1;
            selection.Change(view, 0, true, true);
            Assert.That(selection.Rows, Is.EquivalentTo(new[] { 1, 2, 0 }));
        }

        [Test]
        public void LocalFilterSearchesAllTargetsAndNestedRowsOutsideTheCurrentPage()
        {
            var model = Table();
            var view = new CollectionProjection(model) { Query = "hArBoR" };
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 3 }));
            view.Query = "88";
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 3 }));

            Second.table.Add(new Subject.Item { title = "Other target" });
            model = Inspect(nameof(Subject.table), First, Second);
            view = new CollectionProjection(model) { Query = "OTHER" };
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void InspectorSearchAndNavigationResolveRowsAcrossPages()
        {
            var model = Table();
            Session.Search("harbor");
            var view = new CollectionProjection(model);
            Assert.That(view.Visible, Is.EqualTo(new[] { 3 }));
            var path = "table.Array.data[3].price";
            Session.OnReveal(First, path);
            var root = CollectionView.Create(model.Node);
            Assert.That(root.Q<VisualElement>("collection-row-0"), Is.Null);
            Assert.That(root.Q<VisualElement>("collection-row-3"), Is.Not.Null);
            Assert.That(root.Q<VisualElement>("usp:" + path), Is.Not.Null);
            Assert.That(root.Q<IntegerField>("collection-page").value, Is.EqualTo(2));
        }

        [Test]
        public void GlobalSearchCanMatchAHeaderThenRecomputeFromEditedValues()
        {
            var model = Table();
            Session.Search("table");
            var view = new CollectionProjection(model);
            Assert.That(view.Count, Is.EqualTo(model.Count));
            Session.Search("harbor");
            view.Refresh();
            Assert.That(view.Count, Is.EqualTo(1));
            First.table[3] = new Subject.Item { title = "Replaced" };
            Session.Refresh("table");
            Session.Flush();
            view.Refresh();
            Assert.That(view.Count, Is.Zero);
        }

        [Test]
        public void SmallListsKeepSearchAvailableWithoutOccupyingAnotherRow()
        {
            First.list = new List<int> { 2, 4 };
            var panel = new CollectionPanel(Inspect(nameof(Subject.list)));
            var filters = panel.Root.Q<VisualElement>("collection-filters");
            Assert.That(filters.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(panel.Root.Q<Button>("collection-filter").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            panel.ShowFilters = true;
            panel.Render();
            Assert.That(filters.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(panel.Root.Q<VisualElement>("collection-search"), Is.Not.Null);
        }

        [Test]
        public void DrawerRestrictionsApplyToControlsAndCommands()
        {
            First.lockedSize.Add(4);
            var model = Inspect(nameof(Subject.lockedSize));
            var panel = new CollectionPanel(model);
            Assert.That(panel.Root.Q<VisualElement>("collection-size"), Is.Null);
            Assert.That(panel.Root.Q<VisualElement>("collection-add"), Is.Null);
            panel.Selection.Rows.Add(0);
            panel.Remove();
            panel.Duplicate();
            panel.Move(1);
            Assert.That(First.lockedSize, Is.EqualTo(new[] { 4 }));
            Assert.That(panel.View.CanMove, Is.False);
        }

        [Test]
        public void LargeListBuildsOnlyTheCurrentPageAndKeepsExistingCellsOnRefresh()
        {
            First.list = Enumerable.Range(0, 2500).ToList();
            var model = Inspect(nameof(Subject.list));
            var panel = new CollectionPanel(model);
            var row = panel.Root.Q<VisualElement>("collection-row-0");
            Assert.That(row, Is.Not.Null);
            Assert.That(panel.Root.Query<VisualElement>(className: "usp-c-row").ToList().Count, Is.EqualTo(20));
            panel.Render();
            Assert.That(panel.Root.Q<VisualElement>("collection-row-0"), Is.SameAs(row));
            panel.Filter("2499", false);
            Assert.That(panel.Root.Q<VisualElement>("collection-row-2499"), Is.Not.Null);
            Assert.That(panel.Root.Q<VisualElement>("collection-row-0"), Is.Null);
        }

        [TestCase("table.Array.data[121].price", 121)]
        [TestCase("table.Array.data[3].children.Array.data[2].id", 3)]
        [TestCase("table.Array.data[0]", 0)]
        [TestCase("other.table.Array.data[3]", -1)]
        [TestCase("table.Array.data[-1]", -1)]
        [TestCase("table.Array.data[5]garbage", -1)]
        public void NavigationMatchesOnlyTheExactCollectionPrefix(string path, int expected)
        {
            Assert.That(CollectionProjection.RevealIndex("table", path), Is.EqualTo(expected));
        }
    }
}
