using BepInEx.Configuration;

namespace ForgeOfPotentialRepair
{
    internal sealed class ForgeSettings
    {
        internal readonly ConfigEntry<bool> BadLuckProtection;
        internal readonly ConfigEntry<bool> IdolPromotion;
        internal readonly ConfigEntry<bool> IdolConversion;
        internal readonly ConfigEntry<bool> RefinementCap;
        internal readonly ConfigEntry<int> ExtraQualityLevels;
        internal readonly ConfigEntry<bool> HideForgeGlow;

        internal ForgeSettings(ConfigFile config)
        {
            BadLuckProtection = config.Bind("Refinement", "BadLuckProtection", true,
                "Guarantee the next refinement after this item breaks twice at the same quality.");
            RefinementCap = config.Bind("Refinement", "EnableRefinementCap", false,
                "Limit how many levels the Forge can add above an item's normal maximum quality.");
            ExtraQualityLevels = config.Bind("Refinement", "MaxExtraQualityLevels", 3,
                new ConfigDescription("Extra quality levels allowed when the cap is enabled.", new AcceptableValueRange<int>(0, 100)));
            IdolPromotion = config.Bind("Idol Exchange", "EnableIdolPromotion", true,
                "Exchange two identical idols and one unit of the next tier's material for one idol of that tier.");
            IdolConversion = config.Bind("Idol Exchange", "EnableIdolConversion", true,
                "Exchange one idol and ten coins for the opposite type in the same tier.");
            HideForgeGlow = config.Bind("Appearance", "HideForgeGlow", false,
                "Hide the visual effects from refining equipment. Changes apply when visuals are recreated, such as on re-equip or reload.");
        }
    }
}
