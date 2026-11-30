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

        [Header("Dynamic Pack List")]
        [Tooltip("The ShopButton prefab to instantiate for each pack.")]
        [SerializeField] private RectTransform _packButtonPrefab;
        [Tooltip("The VerticalLayoutGroup Content transform where pack buttons are spawned.")]
        [SerializeField] private Transform _packButtonContainer;

        private IEventBus _eventBus;
        private ZoneService _zoneService;
        private ShopService _shopService;
        private string _activeZoneId;
        
        private readonly List<GameObject> _spawnedRoots = new();
        private readonly List<Button> _spawnedButtons = new();
        private readonly List<TextMeshProUGUI> _spawnedTexts = new();

        public void Initialize(IEventBus eventBus, ZoneService zoneService, ShopService shopService, string activeZoneId)
        {
            _eventBus = eventBus;
            _zoneService = zoneService;
            _shopService = shopService;
            _activeZoneId = activeZoneId;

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

            foreach (var button in _spawnedButtons)
                if (button != null) button.onClick.RemoveAllListeners();

            if (_openShopButton != null) _openShopButton.onClick.RemoveListener(ToggleShop);
            if (_closeShopButton != null) _closeShopButton.onClick.RemoveListener(CloseShop);
        }

        private void EnsureButtonCount(int requiredCount)
        {
            while (_spawnedButtons.Count < requiredCount)
            {
                int packIndex = _spawnedButtons.Count;
                RectTransform root = Instantiate(_packButtonPrefab, _packButtonContainer);

                Button btn = root.GetComponentInChildren<Button>();
                TextMeshProUGUI label = root.GetComponentInChildren<TextMeshProUGUI>();

                btn.onClick.AddListener(() => TryBuyPackAtIndex(packIndex));

                _spawnedRoots.Add(root.gameObject);
                _spawnedButtons.Add(btn);
                _spawnedTexts.Add(label);
            }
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
            int packCount = packs != null ? packs.Count : 0;

            EnsureButtonCount(packCount);

            for (int i = 0; i < _spawnedButtons.Count; i++)
            {
                bool hasPack = i < packCount && packs[i] != null;
                _spawnedRoots[i].SetActive(hasPack);

                if (hasPack && _spawnedTexts[i] != null)
                {
                    CardPackDefinition pack = packs[i];
                    string displayName = string.IsNullOrEmpty(pack.DisplayName)
                        ? $"Pack {i + 1}"
                        : pack.DisplayName;

                    _spawnedTexts[i].text = $"{displayName}\n(${pack.Price})";
                }
            }

            EvaluateButtonStates(zone.Wallet.Balance);
        }

        private void EvaluateButtonStates(CurrencyValue currentBalance)
        {
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null || zone.Definition.AvailablePacks == null) return;

            List<CardPackDefinition> packs = zone.Definition.AvailablePacks;

            for (int i = 0; i < packs.Count && i < _spawnedButtons.Count; i++)
            {
                if (packs[i] != null)
                {
                    _spawnedButtons[i].interactable = currentBalance >= packs[i].Price;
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