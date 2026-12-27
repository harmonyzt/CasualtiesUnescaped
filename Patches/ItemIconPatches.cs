using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>An item in a grid, a slot or the quick bar got its picture. Installed only once there is something to swap.</summary>
    [HarmonyPatch(typeof(ItemView), nameof(ItemView.IconChangedHandler))]
    internal static class ItemViewIconPatch
    {
        private static void Postfix(ItemView __instance)
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
        }
    }

    /// <summary>The same for the plain item pictures in windows and lists.</summary>
    [HarmonyPatch(typeof(ItemIconView), nameof(ItemIconView.OnIconChanged))]
    internal static class PlainIconPatch
    {
        private static void Postfix(ItemIconView __instance)
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
        }
    }

    /// <summary>The picture that follows the mouse while an item is dragged.</summary>
    [HarmonyPatch(typeof(DraggedItemView), nameof(DraggedItemView.Construct))]
    internal static class DraggedItemPatch
    {
        private static void Postfix(DraggedItemView __instance)
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
        }
    }

    [HarmonyPatch(typeof(DraggedItemView), nameof(DraggedItemView.OnIconChanged))]
    internal static class DraggedIconPatch
    {
        private static void Postfix(DraggedItemView __instance)
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
        }
    }

    /// <summary>The model in an item's window.</summary>
    [HarmonyPatch(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.SetupItemPreview))]
    internal static class ItemPreviewPatch
    {
        private static void Postfix(ItemSpecificationPanel __instance)
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
        }
    }

    [HarmonyPatch(typeof(InventoryScreenHealthPanel), nameof(InventoryScreenHealthPanel.Show))]
    internal static class HealthTabPatch
    {
        private static void Postfix()
        {
            CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnHealthTab();
        }
    }
}
