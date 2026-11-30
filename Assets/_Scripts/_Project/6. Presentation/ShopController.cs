using System.Collections.Generic;
using Game.Core;
using Game.Foundation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation
{
    public class ShopController : MonoBehaviour
    {
        [Header("Shop Panel & Navigation")]
        [Tooltip("The parent GameObject containing the shop background, pack buttons, and the X button.")]
        [SerializeField] private GameObject _shopPanel;
        [Tooltip("The always-visible HUD button that toggles the shop open/closed.")]
        [SerializeField] private Button _openShopButton;
        [Tooltip("The 'X' button inside the shop panel that closes it.")]
        [SerializeField] private Button _closeShopButton;

        [Header("UI Pack Buttons")]
        [SerializeField] private Button _buyBasicButton;
        [SerializeField] private Button _buyMultiplierButton;
        [SerializeField] private Button _buyBufferButton;

        [Header("UI Price Texts")]
        [SerializeField] private TextMeshProUGUI _basicPriceText;
        [SerializeField] private TextMeshProUGUI _multiplierPriceText;
        [SerializeField] private TextMeshProUGUI _bufferPriceText;

        private IEventBus _eventBus;
        private ZoneService _zoneService;
        private ShopService _shopService;
        private string _activeZoneId;

        private Button[] _buttons;
        private TextMeshProUGUI[] _priceTexts;

        public void Initialize(IEventBus eventBus, ZoneService zoneService, ShopService shopService, string activeZoneId)
        {
            _eventBus = eventBus;
            _zoneService = zoneService;
            _shopService = shopService;
            _activeZoneId = activeZoneId;

            _buttons = new[] { _buyBasicButton, _buyMultiplierButton, _buyBufferButton };
            _priceTexts = new[] { _basicPriceText, _multiplierPriceText, _bufferPriceText };

            for (int i = 0; i < _buttons.Length; i++)
            {
                int packIndex = i;
                _buttons[i].onClick.AddListener(() => TryBuyPackAtIndex(packIndex));
            }

            if (_openShopButton != null)
                _openShopButton.onClick.AddListener(ToggleShop);

            if (_closeShopButton != null)
                _closeShopButton.onClick.AddListener(CloseShop);

            if (_shopPanel != null)
                _shopPanel.SetActive(false);

            _eventBus.Subscribe<CurrencyChangedEvent>(OnCurrencyChanged);
            _eventBus.Subscribe<ActiveZoneChangedEvent>(OnActiveZoneChanged);
            _eventBus.Subscribe<UIPanelOpenedEvent>(OnOtherPanelOpened);

            RefreshShopForActiveZone();
        }

        private void OnDestroy()
        {
            if (_eventBus != null)
            {
                _eventBus.Unsubscribe<CurrencyChangedEvent>(OnCurrencyChanged);
                _eventBus.Unsubscribe<ActiveZoneChangedEvent>(OnActiveZoneChanged);
                _eventBus.Unsubscribe<UIPanelOpenedEvent>(OnOtherPanelOpened);
            }

            if (_buttons != null)
            {
                foreach (var button in _buttons)
                    if (button != null) button.onClick.RemoveAllListeners();
            }

            if (_openShopButton != null) _openShopButton.onClick.RemoveListener(ToggleShop);
            if (_closeShopButton != null) _closeShopButton.onClick.RemoveListener(CloseShop);
        }

        private void ToggleShop()
        {
            if (_shopPanel == null) return;

            bool newState = !_shopPanel.activeSelf;
            _shopPanel.SetActive(newState);

            if (newState)
            {
                _eventBus.Publish(new UIPanelOpenedEvent(this));
                RefreshShopForActiveZone();
            }
        }

        private void CloseShop()
        {
            if (_shopPanel != null)
                _shopPanel.SetActive(false);
        }

        private void OnActiveZoneChanged(ActiveZoneChangedEvent evt)
        {
            _activeZoneId = evt.ActiveZoneId;
            RefreshShopForActiveZone();
        }

        private void OnCurrencyChanged(CurrencyChangedEvent evt)
        {
            if (evt.ZoneId == _activeZoneId)
            {
                EvaluateButtonStates(evt.NewBalance);
            }
        }

        private void RefreshShopForActiveZone()
        {
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null) return;

            List<CardPackDefinition> packs = zone.Definition.AvailablePacks;

            for (int i = 0; i < _buttons.Length; i++)
            {
                bool hasPack = packs != null && i < packs.Count && packs[i] != null;
                _buttons[i].gameObject.SetActive(hasPack);

                if (hasPack)
                {
                    CardPackDefinition pack = packs[i];
                    string displayName = string.IsNullOrEmpty(pack.DisplayName)
                        ? $"Pack {i + 1}"
                        : pack.DisplayName;

                    _priceTexts[i].text = $"{displayName}\n(${pack.Price})";
                }
            }

            EvaluateButtonStates(zone.Wallet.Balance);
        }

        private void EvaluateButtonStates(CurrencyValue currentBalance)
        {
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null || zone.Definition.AvailablePacks == null) return;

            List<CardPackDefinition> packs = zone.Definition.AvailablePacks;

            for (int i = 0; i < _buttons.Length; i++)
            {
                if (i < packs.Count && packs[i] != null)
                {
                    _buttons[i].interactable = currentBalance >= packs[i].Price;
                }
            }
        }

        private void TryBuyPackAtIndex(int index)
        {
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null || zone.Definition.AvailablePacks == null) return;

            if (index < 0 || index >= zone.Definition.AvailablePacks.Count) return;

            CardPackDefinition packDef = zone.Definition.AvailablePacks[index];
            if (packDef == null) return;

            if (!(zone.Wallet.Balance >= packDef.Price))
            {
                EvaluateButtonStates(zone.Wallet.Balance);
                return;
            }

            _shopService.TryOpenPack(zone, packDef);

            RefreshShopForActiveZone();
        }

        private void OnOtherPanelOpened(UIPanelOpenedEvent evt)
        {
            if (evt.Sender != (object)this)
            {
                CloseShop();
            }
        }
    }
}