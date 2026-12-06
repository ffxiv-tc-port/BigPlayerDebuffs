using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.Types;

namespace BigPlayerDebuffs
{
    internal unsafe class Common {
        public static IDalamudPluginInterface PluginInterface { get; private set; }
        public static IGameGui GameGui { get; private set; }

        public Common(IDalamudPluginInterface pluginInterface, IGameGui gameGui)
        {
            PluginInterface = pluginInterface;
            GameGui = gameGui;
        }
        public static AtkUnitBase* GetUnitBase(string name, int index = 1)
        {
            return (AtkUnitBase*)GameGui.GetAddonByName(name, index).Address;
        }
    }

    public class BigPlayerDebuffs: IDalamudPlugin {
        public string Name => "BigPlayerDebuffs";

        // 兩個狀態欄視窗重建後節點回到 ULD 預設值，快取要跟著作廢，否則個數沒變就不會重套。
        private static readonly string[] TargetStatusAddons = ["_TargetInfo", "_TargetInfoBuffDebuff"];

        public static IDalamudPluginInterface PluginInterface { get; private set; }
        public static ITargetManager TargetManager{ get; private set; }
        public static IFramework Framework { get; private set; }
        public static ICommandManager CommandManager { get; private set; }
        public static IObjectTable Objects { get; private set; }
        public static IPluginLog PluginLog { get; private set; }
        public static IAddonLifecycle AddonLifecycle { get; private set; }

        public BigPlayerDebuffsConfig PluginConfig { get; private set; }

        private bool drawConfigWindow;

        internal Common common;

        int curSecondRowOffset = 41;
        int curDebuffs = -1;

        public BigPlayerDebuffs(
                IDalamudPluginInterface pluginInterface,
                ICommandManager commandManager,
                IFramework framework,
                IObjectTable objects,
                IGameGui gameGui,
                ITargetManager targets,
                IPluginLog pluginLog,
                IAddonLifecycle addonLifecycle
            )
        {
            PluginInterface = pluginInterface;
            Framework = framework;
            CommandManager = commandManager;
            Objects = objects;
            TargetManager = targets;
            PluginLog = pluginLog;
            AddonLifecycle = addonLifecycle;

            this.common = new Common(pluginInterface, gameGui);


            this.PluginConfig = (BigPlayerDebuffsConfig)pluginInterface.GetPluginConfig() ?? new BigPlayerDebuffsConfig();
            this.PluginConfig.Init(this, pluginInterface);

            PluginInterface.UiBuilder.Draw += this.BuildUI;
            PluginInterface.UiBuilder.OpenConfigUi += this.OnOpenConfig;
            // Adds another button that is doing the same but for the main ui of the plugin
            PluginInterface.UiBuilder.OpenMainUi += this.OnOpenConfig;
            AddonLifecycle.RegisterListener(AddonEvent.PostSetup, TargetStatusAddons, this.OnTargetStatusAddonSetup);
            Framework.Update += FrameworkOnUpdate;
            SetupCommands();

        }

        public void InvalidateState()
        {
            curDebuffs = -1;
            curSecondRowOffset = -1;
            UpdateTargetStatus();
        }

        // 只作廢快取、不碰節點：下一次 FrameworkOnUpdate 會照目前的個數重套。
        private void OnTargetStatusAddonSetup(AddonEvent type, AddonArgs args)
        {
            curDebuffs = -1;
            curSecondRowOffset = -1;
        }


        public void Dispose() {
            PluginInterface.UiBuilder.Draw -= this.BuildUI;
            PluginInterface.UiBuilder.OpenConfigUi -= OnOpenConfig;
            PluginInterface.UiBuilder.OpenMainUi -= OnOpenConfig;
            AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, TargetStatusAddons, this.OnTargetStatusAddonSetup);

            Framework.Update -= FrameworkOnUpdate;

            ResetTargetStatus();

            PluginInterface = null;

            RemoveCommands();
        }

        private void FrameworkOnUpdate(IFramework framework)
        {
#if DEBUG
            try
            {
                UpdateTargetStatus();
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex.ToString());
            }
#else
            UpdateTargetStatus();
#endif
        }

        private unsafe void UpdateTargetStatus()
        {
            if (TargetManager.Target is IBattleChara target)
            {
                var playerAuras = 0;

                var localPlayerId = Objects.LocalPlayer?.GameObjectId;
                // 清單每取一次、索引子每取一格都會配一個包裝；這裡只取一次清單、每格只讀當幀的位址。
                // 有效格數由遊戲決定（30 或 60，也可能更少），只數有效的那幾格。
                var statusList = target.StatusList;
                var statusCount = Math.Min(statusList.Length, 60);
                for (var i = 0; i < statusCount; i++)
                {
                    var statusAddress = statusList.GetStatusAddress(i);
                    if (statusAddress == nint.Zero) break;
                    if (((FFXIVClientStructs.FFXIV.Client.Game.Status*)statusAddress)->SourceObject.ObjectId == localPlayerId) playerAuras++;
                }

                if (this.curDebuffs != playerAuras) {

                    var playerScale = this.PluginConfig.bScale;

                    var targetInfoUnitBase = Common.GetUnitBase("_TargetInfo", 1);
                    if (targetInfoUnitBase == null) return;
                    if (targetInfoUnitBase->UldManager.NodeList == null || targetInfoUnitBase->UldManager.NodeListCount < 53) return;

                    var targetInfoStatusUnitBase = Common.GetUnitBase("_TargetInfoBuffDebuff", 1);
                    if (targetInfoStatusUnitBase == null) return;
                    if (targetInfoStatusUnitBase->UldManager.NodeList == null || targetInfoStatusUnitBase->UldManager.NodeListCount < 32) return;

                    this.curDebuffs = playerAuras;

                    var adjustOffsetY = -(int)(41 * (playerScale-1.0f)/4.5);

                    var xIncrement = (int)((playerScale - 1.0f) * 25);

                    // Split Target Frame

                    var growingOffsetX = 0;
                    for (var i = 0; i < 15; i++)
                    {
                        var node = targetInfoStatusUnitBase->UldManager.NodeList[31 - i];
                        node->X = i * 25 + growingOffsetX;

                        if (i < playerAuras)
                        {
                            node->ScaleX = playerScale;
                            node->ScaleY = playerScale;
                            node->Y = adjustOffsetY;
                            growingOffsetX += xIncrement;
                        }
                        else
                        {
                            node->ScaleX = 1.0f;
                            node->ScaleY = 1.0f;
                            node->Y = 0;
                        }
                        node->DrawFlags |= 0x1; // 0x1 flag i'm guessing recalculates only for this node
                    }

                    // Merged Target Frame

                    growingOffsetX = 0;
                    for (var i = 0; i < 15; i++)
                    {
                        var node = targetInfoUnitBase->UldManager.NodeList[32 - i];
                        node->X = i * 25 + growingOffsetX;

                        if (i < playerAuras)
                        {
                            node->ScaleX = playerScale;
                            node->ScaleY = playerScale;
                            node->Y = adjustOffsetY;
                            growingOffsetX += xIncrement;
                        }
                        else
                        {
                            node->ScaleX = 1.0f;
                            node->ScaleY = 1.0f;
                            node->Y = 0;
                        }
                        node->DrawFlags |= 0x1;
                    }

                    ///////////////////

                    var newSecondRowOffset = (playerAuras > 0) ? (int)(playerScale*41) : 41;

                    if (newSecondRowOffset != this.curSecondRowOffset)
                    {
                        // Split Target Frame Second Row
                        for (var i = 16; i >= 2; i--)
                        {
                            targetInfoStatusUnitBase->UldManager.NodeList[i]->Y = newSecondRowOffset;
                            targetInfoStatusUnitBase->UldManager.NodeList[i]->DrawFlags |= 0x1;
                        }
                        // Merged Target Frame Second Row
                        for (var i = 17; i >= 3; i--)
                        {
                            targetInfoUnitBase->UldManager.NodeList[i]->Y = newSecondRowOffset;
                            targetInfoUnitBase->UldManager.NodeList[i]->DrawFlags |= 0x1;
                        }
                        this.curSecondRowOffset = newSecondRowOffset;
                    }

                    // Setting 0x4 flag on the root element to recalculate the scales down the tree
                    targetInfoStatusUnitBase->UldManager.NodeList[1]->DrawFlags |= 0x4;
                    targetInfoStatusUnitBase->UldManager.NodeList[1]->DrawFlags |= 0x1;
                    targetInfoUnitBase->UldManager.NodeList[2]->DrawFlags |= 0x4;
                    targetInfoUnitBase->UldManager.NodeList[2]->DrawFlags |= 0x1;

                }
            }

        }

        private unsafe void ResetTargetStatus()
        {
            var targetInfoUnitBase = Common.GetUnitBase("_TargetInfo", 1);
            if (targetInfoUnitBase == null) return;
            if (targetInfoUnitBase->UldManager.NodeList == null || targetInfoUnitBase->UldManager.NodeListCount < 53) return;

            var targetInfoStatusUnitBase = Common.GetUnitBase("_TargetInfoBuffDebuff", 1);
            if (targetInfoStatusUnitBase == null) return;
            if (targetInfoStatusUnitBase->UldManager.NodeList == null || targetInfoStatusUnitBase->UldManager.NodeListCount < 32) return;

            for (var i = 0; i < 15; i++)
            {
                var node = targetInfoStatusUnitBase->UldManager.NodeList[31 - i];
                node->ScaleX = 1.0f;
                node->ScaleY = 1.0f;
                node->X = i * 25;
                node->Y = 0;
                node->DrawFlags |= 0x1;

                node = targetInfoUnitBase->UldManager.NodeList[32 - i];
                node->ScaleX = 1.0f;
                node->ScaleY = 1.0f;
                node->X = i * 25;
                node->Y = 0;
                node->DrawFlags |= 0x1;
            }
            // 第二列的範圍必須和 UpdateTargetStatus 一致；多一格就會蓋到第一列最後一個圖示。
            for (var i = 16; i >= 2; i--)
            {
                targetInfoStatusUnitBase->UldManager.NodeList[i]->Y = 41;
                targetInfoStatusUnitBase->UldManager.NodeList[i]->DrawFlags |= 0x1;
            }
            for (var i = 17; i >= 3; i--)
            {
                targetInfoUnitBase->UldManager.NodeList[i]->Y = 41;
                targetInfoUnitBase->UldManager.NodeList[i]->DrawFlags |= 0x1;
            }

            targetInfoStatusUnitBase->UldManager.NodeList[1]->DrawFlags |= 0x4;
            targetInfoUnitBase->UldManager.NodeList[2]->DrawFlags |= 0x4;
        }



        public void SetupCommands() {
            CommandManager.AddHandler("/bigplayerdebuffs", new Dalamud.Game.Command.CommandInfo(OnConfigCommandHandler) {
                HelpMessage = $"開啟 {this.Name} 設定視窗",
                ShowInHelp = true
            });
        }

        private void OnOpenConfig()
        {
            drawConfigWindow = true;
        }

        public void OnConfigCommandHandler(string command, string args) {
            drawConfigWindow = !drawConfigWindow;
        }

        public void RemoveCommands() {
            CommandManager.RemoveHandler("/bigplayerdebuffs");
        }

        private void BuildUI() {
            drawConfigWindow = drawConfigWindow && PluginConfig.DrawConfigUI();
        }
    }
}
