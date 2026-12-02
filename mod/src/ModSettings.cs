// "Ocultar nomes das fases" e "Ocultar julgamentos" dentro do menu de opções do próprio jogo (pausa > Opções),
// na mesma aba do anti-aliasing. Os mesmos valores aparecem em Online > Opções.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AdofaiOnlineMod
{
    internal static class GameSettings
    {
        private const string LevelName = "modHideLevelName";
        private const string HitText = "modHideHitText";

        private static string Tr(string en, string pt, string ko)
        {
            return RDString.language == SystemLanguage.Portuguese ? pt : RDString.language == SystemLanguage.Korean ? ko : en;
        }

        private static string Label(string name)
        {
            return name == LevelName
                ? Tr("Hide Level Names", "Ocultar nomes das fases", "레벨 이름 숨기기")
                : Tr("Hide Hit Judgments", "Ocultar julgamentos", "판정 숨기기");
        }

        private static bool IsOurs(string name)
        {
            return name == LevelName || name == HitText;
        }

        private static void Show(PauseSettingButton button)
        {
            bool on = button.name == LevelName ? OnlineOptions.HideLevelName : OnlineOptions.HideHitText;
            button.label.text = Label(button.name);
            button.label.SetLocalizedFont();
            button.valueLabel.text = RDString.Get(on ? "pauseMenu.settings.on" : "pauseMenu.settings.off");
            button.valueLabel.SetLocalizedFont();
        }

        [HarmonyPatch(typeof(SettingsMenu), "GenerateSettings")]
        internal static class Add
        {
            private static void Postfix(SettingsMenu __instance)
            {
                var menu = Traverse.Create(__instance);
                var tabs = menu.Field("settingsTabs").GetValue<List<List<PauseSettingButton>>>();
                var prefab = menu.Field("buttonPrefab").GetValue<Object>() as GameObject;
                var content = menu.Field("settingsScrollRectContent").GetValue<RectTransform>();
                if (tabs == null || tabs.Count == 0 || prefab == null || content == null)
                {
                    Plugin.Log.LogWarning("menu de opções do jogo diferente: as opções de ocultar ficam só em Online > Opções");
                    return;
                }
                var tab = tabs.Find(list => list.Exists(b => b.name == "antiAliasing")) ?? tabs[0];
                foreach (string name in new[] { LevelName, HitText })
                {
                    var button = Object.Instantiate(prefab, content).GetComponent<PauseSettingButton>();
                    button.name = name;
                    button.type = "Bool";
                    button.hasDescription = true;
                    button.descriptionKey = "";
                    tab.Add(button);
                    Show(button);
                    button.SetFocus(false);
                }
            }
        }

        [HarmonyPatch(typeof(SettingsMenu), nameof(SettingsMenu.UpdateSetting))]
        internal static class Change
        {
            private static bool Prefix(PauseSettingButton setting, SettingsMenu.Interaction action)
            {
                if (!IsOurs(setting.name))
                {
                    return true;
                }
                if (action == SettingsMenu.Interaction.Increment || action == SettingsMenu.Interaction.Decrement)
                {
                    if (setting.name == LevelName)
                    {
                        OnlineOptions.HideLevelName = !OnlineOptions.HideLevelName;
                    }
                    else
                    {
                        OnlineOptions.HideHitText = !OnlineOptions.HideHitText;
                    }
                    setting.PlayArrowAnimation(action == SettingsMenu.Interaction.Increment);
                }
                Show(setting);
                return false;
            }
        }

        [HarmonyPatch(typeof(PauseSettingButton), nameof(PauseSettingButton.GetDescriptionText))]
        internal static class Describe
        {
            private static bool Prefix(PauseSettingButton __instance, ref string __result)
            {
                if (!IsOurs(__instance.name))
                {
                    return true;
                }
                __result = __instance.name == LevelName
                    ? Tr("Hides the level name shown on screen inside a level.", "Oculta o nome da fase mostrado na tela dentro da fase.", "레벨 안에서 화면에 표시되는 레벨 이름을 숨깁니다.")
                    : Tr("Hides the accuracy texts (Perfect, Late Perfect, etc.) shown when you hit a tile.", "Oculta os textos de precisão (Perfeito, Tarde perfeito etc.) mostrados ao acertar um tile.", "타일을 칠 때 표시되는 판정 텍스트를 숨깁니다.");
                return false;
            }
        }
    }
}
