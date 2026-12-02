// Extras do mod: ocultar o nome da fase e os julgamentos, e o convite para o Online ao abrir o jogo.
using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static PortUi;

namespace AdofaiOnlineMod
{
    // ocultar os textos de precisão (Perfeito, Tarde...) que aparecem ao acertar um tile
    [HarmonyPatch(typeof(scrHitTextManager), "ShowHitText")]
    internal static class HideHitText
    {
        private static bool Prefix()
        {
            return !OnlineOptions.HideHitText;
        }
    }

    // ocultar o nome da fase que aparece dentro dela; só religa o texto que foi desligado aqui
    internal class LevelNameVisibility : MonoBehaviour
    {
        private Text hidden;

        private void LateUpdate()
        {
            var ui = scrUIController.instance;
            Text text = ui != null ? ui.txtLevelName : null;
            if (text == null)
            {
                return;
            }
            if (OnlineOptions.HideLevelName)
            {
                if (text.enabled)
                {
                    text.enabled = false;
                    hidden = text;
                }
            }
            else if (hidden == text)
            {
                text.enabled = true;
                hidden = null;
            }
        }
    }

    // convite para o modo online no menu principal: uma vez por abertura do jogo
    [HarmonyPatch(typeof(scnLevelSelect), "Start")]
    internal static class PromoAttach
    {
        private static void Postfix()
        {
            if (!ModPromo.shown && Plugin.OnlinePromoEntry.Value && (ServerConfig.Primary.Length > 0 || ServerConfig.Fallback.Length > 0))
            {
                ModPromo.shown = true;
                new GameObject("OnlinePromo").AddComponent<ModPromo>();
            }
        }
    }

    internal class ModPromo : MonoBehaviour
    {
        internal static bool shown;
        internal static ModPromo Current;
        private static int closedFrame = -1;

        // continua valendo no quadro do clique que fechou: o mesmo clique não pode entrar numa fase atrás
        internal static bool Blocking => Current != null || Time.frameCount <= closedFrame + 1;

        private static string Tr(string pt, string en, string ko)
        {
            return Loc.Language == Loc.Lang.Portuguese ? pt : Loc.Language == Loc.Lang.Korean ? ko : en;
        }

        private IEnumerator Start()
        {
            Current = this;
            yield return new WaitForSecondsRealtime(1.5f); // deixa o menu aparecer
            OnlineOptions.ApplyLanguage();
            Transform canvas = MakeCanvas(transform, "OnlinePromoUi", 600);
            var dim = PortUi.MakePanel(canvas, "Dim", new Color(0f, 0f, 0f, 0.62f));
            Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var card = PortUi.MakePanel(canvas, "Card", new Color(0.09f, 0.08f, 0.13f, 0.98f)).rectTransform;
            Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 520f));

            Line(card, Tr("Jogue online!", "Play online!", "온라인으로 플레이!"), 72, Color.white, -30f, 100f);
            Line(card, Tr("Crie uma sala ou entre na de um amigo. Até 8 jogadores, grátis.",
                "Create a room or join a friend's. Up to 8 players, free.",
                "방을 만들거나 친구의 방에 들어가세요. 최대 8명, 무료."), 36, new Color(1f, 1f, 1f, 0.9f), -160f, 60f);

            var play = Tint(Fill(MakeStoneButton(card, Tr("Jogar online", "Play online", "온라인 플레이"), 44, () => Close(true), bright: true)), Green);
            Place((RectTransform)play.transform, new Vector2(0.5f, 0f), new Vector2(-260f, 130f), new Vector2(460f, 110f), new Vector2(0.5f, 0f));
            var later = Fill(MakeStoneButton(card, Tr("Agora não", "Not now", "나중에"), 42, () => Close(false)));
            Place((RectTransform)later.transform, new Vector2(0.5f, 0f), new Vector2(260f, 130f), new Vector2(460f, 110f), new Vector2(0.5f, 0f));
            var never = PortUi.MakeButton(card, Tr("Não mostrar mais", "Don't show again", "다시 보지 않기"), 28, () =>
            {
                Plugin.OnlinePromoEntry.Value = false;
                Close(false);
            });
            Place((RectTransform)never.transform, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(420f, 66f), new Vector2(0.5f, 0f));
        }

        private static void Line(RectTransform card, string text, int size, Color color, float y, float height)
        {
            var t = PortUi.MakeText(card, text, size, color);
            t.alignment = TextAnchor.MiddleCenter;
            Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(1040f, height), new Vector2(0.5f, 1f));
        }

        internal void Close(bool goOnline)
        {
            if (Current != this)
            {
                return;
            }
            Current = null;
            closedFrame = Time.frameCount;
            Destroy(gameObject);
            if (goOnline && ADOBase.controller != null)
            {
                OnlineScreen.openOnArrival = true;
                ADOBase.controller.PortalTravelAction(Portal.CustomLevelsScene);
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null; // a cena mudou com o convite aberto
            }
        }
    }
}
