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
        public Image borderImage;
        public Image icon;
        public Image cooldownOverlay;
        public TMP_Text hotkeyLabel;
        public TMP_Text cooldownLabel;
        public TMP_Text manaOrStackLabel;
        public Outline highlightOutline;
    }

    [Serializable]
    public struct LootRowView
    {
        public GameObject root;
        public Button button;
        public Image borderImage;
        public Image icon;
        public TMP_Text nameLabel;
        public TMP_Text countLabel;
    }

    [Serializable]
    public struct InventorySlotView
    {
        public Button button;
        public Image frame;
        public Image borderImage;
        public Image icon;
        public TMP_Text countLabel;
    }

    [Serializable]
    public struct DamagePopupView
    {
        public RectTransform root;
        public TMP_Text valueLabel;
        public Image critLightningIcon;
    }

    [Serializable]
    public struct ShopOfferSlotView
    {
        public GameObject root;
        public Button buyButton;
        public Image icon;
        public TMP_Text titleLabel;
        public TMP_Text descriptionLabel;
        public TMP_Text priceLabel;
        public TMP_Text buyLabel;
    }

    /// <summary>
    /// Serialized scene-authored HUD references for third-person Warcraft-style gameplay.
    /// No UI elements are ever constructed at runtime.
    /// </summary>
    public sealed class GameplayHudView : MonoBehaviour
    {
        [Header("Top Stage & Navigation")]
        public TMP_Text stageTitleLabel;
        public TMP_Text goldAndJunkLabel;
        public Button shopButton;
        public Button saveButton;
        public Button newRunButton;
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

        [Header("Bottom Action Bar: Attack -> Actives -> Passives -> Items -> Bag")]
        public ActionSlotView attackCommandSlot;
        public ActionSlotView[] abilitySlots;
        public ActionSlotView[] itemSlots;
        public Button bagButton;
        public Image bagBorderImage;
        public Image bagIconImage;
        public TMP_Text bagCountLabel;

        [Header("Corpse Loot Window")]
        public GameObject lootPanel;
        public TMP_Text lootTitleLabel;
        public Button lootAllButton;
        public Button lootCloseButton;
        public LootRowView[] lootRows;

        [Header("Full Inventory Window (Мешочек)")]
        public GameObject inventoryPanel;
        public TMP_Text inventoryTitleLabel;
        public TMP_Text inventorySelectedInfoLabel;
        public TMP_Text invGoldLabel;
        public TMP_Text invSilverLabel;
        public TMP_Text invCopperLabel;
        public Image invGoldIcon;
        public Image invSilverIcon;
        public Image invCopperIcon;
        public Button inventoryCloseButton;
        public InventorySlotView[] inventorySlots;
        public InventorySlotView[] equipmentSlots;
        public TMP_Text[] equipmentSlotLabels;

        [Header("Boss Health Bar & Floating Damage Popups")]
        public GameObject bossBarPanel;
        public TMP_Text bossNameLabel;
        public Image bossHpFill;
        public TMP_Text bossHpValueLabel;
        public DamagePopupView[] damagePopups;

        [Header("Between-Locations Shop Panel")]
        public GameObject shopPanel;
        public CanvasGroup shopBackground;
        public TMP_Text shopMerchantLabel;
        public TMP_Text shopGoldLabel;
        public TMP_Text shopJunkPolicyLabel;
        public TMP_Text shopJunkBagLabel;
        public Button sellJunkButton;
        public TMP_Text sellJunkButtonLabel;
        public TMP_Text shopFeedbackLabel;
        public Button shopNextStageButton;
        public Button shopCloseButton;
        public ShopOfferSlotView[] shopOffers;

        public void RefreshShop(ShopMerchantState merchant, HeroLoadout loadout, int stage)
        {
            shopMerchantLabel.text = $"{merchant.merchantName} · Этап {stage}";
            shopGoldLabel.text = $"{loadout.Gold} золота";
            shopJunkPolicyLabel.text = merchant.DescribeJunkPolicy();
            int sellableCount = 0;
            int sellableGold = 0;
            foreach (var stack in loadout.junkBag)
            {
                if (stack == null || stack.count <= 0) continue;
                int price = merchant.GetSellPrice(LootAndShopCatalog.GetJunk(stack.id));
                if (price <= 0) continue;
                sellableCount += stack.count;
                sellableGold += price * stack.count;
            }
            shopJunkBagLabel.text = $"В сумке: {loadout.TotalJunkCount()}\nМожно продать: {sellableCount}";
            sellJunkButton.interactable = sellableGold > 0;
            sellJunkButtonLabel.text = sellableGold > 0 ? $"Продать за {sellableGold}" : "Продать трофеи";

            for (int i = 0; i < shopOffers.Length; i++)
            {
                var slot = shopOffers[i];
                bool hasOffer = i < merchant.offers.Count;
                slot.root.SetActive(hasOffer);
                if (!hasOffer) continue;

                var offer = merchant.offers[i];
                string unavailable = offer.UnavailableReason(loadout, out int price);
                int upgradeLevel = loadout.GetShopUpgradeLevel(offer.upgrade);
                slot.titleLabel.text = offer.title;
                slot.descriptionLabel.text = offer.upgrade == ShopUpgrade.None
                    ? offer.description
                    : $"{offer.description}\nУровень {upgradeLevel}/{HeroLoadout.MaxShopUpgradeLevel}";
                slot.priceLabel.text = offer.purchased || upgradeLevel >= HeroLoadout.MaxShopUpgradeLevel ? "" : $"{price} золота";
                slot.icon.sprite = offer.Icon;
                slot.icon.enabled = slot.icon.sprite;
                slot.buyButton.interactable = unavailable == null;
                slot.buyLabel.text = unavailable ?? "Купить";
            }
        }
    }
}
