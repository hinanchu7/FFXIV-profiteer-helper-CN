using Dalamud.Configuration;
using Dalamud.Plugin;
using ProfiteerHelper.Localization;

namespace ProfiteerHelper.Configuration;

[Serializable]
public sealed class PluginConfiguration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public UiLanguage Language { get; set; } = UiLanguage.Chinese;
    public int MinimumUnitPrice { get; set; } = 1;
    public bool AutoFillNewListings { get; set; }

    public void Normalize()
    {
        MinimumUnitPrice = Math.Clamp(MinimumUnitPrice, 1, 999_999_999);
    }

    public void Save(IDalamudPluginInterface pluginInterface)
    {
        Normalize();
        pluginInterface.SavePluginConfig(this);
    }
}
