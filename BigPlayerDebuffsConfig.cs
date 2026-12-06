using Dalamud.Configuration;
using Dalamud.Plugin;
using Dalamud.Bindings.ImGui;
using System;
using System.Numerics;

namespace BigPlayerDebuffs
{
    public class BigPlayerDebuffsConfig : IPluginConfiguration {
        [NonSerialized]
        private IDalamudPluginInterface pluginInterface;

        [NonSerialized]
        private BigPlayerDebuffs plugin;

        public int Version { get; set; }

        public float bScale = 1.4f;


        public void Init(BigPlayerDebuffs plugin, IDalamudPluginInterface pluginInterface) {
            this.plugin = plugin;
            this.pluginInterface = pluginInterface;
        }

        public void Save() {
            pluginInterface.SavePluginConfig(this);
            plugin.InvalidateState();
        }

        public bool DrawConfigUI() {
            var drawConfig = true;

            // 裸 ImGui 視窗：尺寸以字級為準（GetFontSize 已含 GlobalScale）。
            var unit = ImGui.GetFontSize() / 16f;

            ImGui.SetNextWindowSize(new Vector2(500, 350) * unit, ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowSizeConstraints(new Vector2(500, 350) * unit, new Vector2(560, 650) * unit);
            ImGui.Begin($"{plugin.Name} 設定", ref drawConfig, ImGuiWindowFlags.NoCollapse);

            // 拖動中只即時套用，放開（或 Ctrl＋點輸入完）才存檔一次；兩者都等 End 之後才做，擲例外也不會跳過 End。
            var changed = ImGui.SliderFloat("自己施加的強化狀態／弱化狀態圖示縮放", ref bScale, 1.0F, 4.0F, flags: ImGuiSliderFlags.AlwaysClamp);
            var editFinished = ImGui.IsItemDeactivatedAfterEdit();

            ImGui.End();

            if (editFinished)
                Save();
            else if (changed)
                plugin.InvalidateState();

            return drawConfig;
        }
    }
}
