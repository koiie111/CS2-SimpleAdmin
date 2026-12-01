using CS2_SimpleAdmin.Menus;
using Xunit;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudExternalMenuTests
{
    [Fact]
    public void ReplacingAnExternalMenuDropsItsFormerCommandAndPermissions()
    {
        var registry = new global::CS2_SimpleAdmin.Menus.MenuManager();
        const string categoryId = "fixture-category";
        const string entryId = "fixture-entry";
        registry.RegisterCategory(categoryId, "Проверка", "@css/generic");
        registry.RegisterMenu(
            categoryId,
            entryId,
            "Старый пункт",
            _ => new MenuBuilder("A"),
            "@css/root",
            "css_fixture"
        );

        var category = registry.GetMenuCategories()[categoryId];
        var oldFactory = category.MenuFactories[entryId];
        registry.RegisterMenu(categoryId, entryId, "Новый пункт", _ => new MenuBuilder("B"));

        Assert.NotSame(oldFactory, category.MenuFactories[entryId]);
        Assert.Equal("Новый пункт", category.MenuNames[entryId]);
        Assert.False(category.MenuPermissions.ContainsKey(entryId));
        Assert.False(category.MenuCommandNames.ContainsKey(entryId));
        registry.UnregisterMenu(categoryId, entryId);
        Assert.Empty(category.MenuFactories);
        Assert.Empty(category.MenuNames);
    }
}
