using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Zachet.Gameplay
{
    [Serializable]
    public struct ActionSlotView
    {
        public Button button;
        public Image frame;
        public Image icon;
        public Image cooldownOverlay;
        public TMP_Text hotkeyLabel;
        public TMP_Text cooldownLabel;
        public TMP_Text manaOrStackLabel;
        public Outline highlightOutline;
    }

    /// <summary>
    /// Serialized scene-authored HUD references for third-person Warcraft-style gameplay.
    /// No UI elements are ever constructed at runtime.
    /// </summary>
    public sealed class GameplayHudView : MonoBehaviour
    {
        [Header("Top Stage & Navigation")]
        public TMP_Text stageTitleLabel;
        public Button nextTransitionButton;
        public Button returnToMenuButton;

        [Header("Status & Combat Log")]
        public TMP_Text statusHintLabel;
        public TMP_Text combatLogLabel;

        [Header("Selected Hero / Unit Panel (Bottom Left-of-Center)")]
        public GameObject selectedUnitPanel;
        public Image unitPortraitImage;
        public TMP_Text unitNameLabel;
        public TMP_Text unitAttributesLabel;
        public Image hpBarFill;
        public TMP_Text hpValueLabel;
        public TMP_Text hpRegenLabel;
        public Image manaBarFill;
        public TMP_Text manaValueLabel;
        public TMP_Text manaRegenLabel;

        [Header("Bottom Action Bar: Attack -> Actives -> Passives -> Items")]
        public ActionSlotView attackCommandSlot;
        public ActionSlotView[] abilitySlots;
        public ActionSlotView[] itemSlots;
    }
}
