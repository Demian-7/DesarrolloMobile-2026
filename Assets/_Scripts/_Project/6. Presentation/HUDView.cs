using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using TMPro;
using Game.Foundation;
using Game.Core;

namespace Game.Presentation
{
    public class HUDView : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TextMeshProUGUI _currencyText;
        [SerializeField] private TextMeshProUGUI _rateText;
        [SerializeField] private AdBoostButtonView _adBoostButton;

        [Header("Display")]
        [Tooltip("Text shown before the money amount. Leave empty when using the coin icon.")]
        [SerializeField] private string _currencyPrefix = "$";
        [Tooltip("If no chain step arrives within this time after a rate change, show the rate directly.")]
        [SerializeField] private float _chainWaitSeconds = 0.4f;
        [Tooltip("Font size percentage for the top number in the rate label.")]
        [SerializeField] private int _rateNumberSizePercent = 150;
        
        [Header("Card Info Overlay")]
        [SerializeField] private GameObject _cardInfoOverlay;
        [SerializeField] private TextMeshProUGUI _cardNameRarityText;
        [SerializeField] private TextMeshProUGUI _cardDescriptionText;
        [SerializeField] private TextMeshProUGUI _cardStatsText;

        private IEventBus _eventBus;
        private ZoneService _zoneService;
        private string _activeZoneId;

        private Guid _selectedCardId = Guid.Empty;

        private AnimatedLabel _currencyLabel;
        private AnimatedLabel _rateLabel;

        private CurrencyValue _lastBalance;
        private bool _hasLastBalance;

        private CurrencyValue _targetRate;
        private CurrencyValue _settledRate;
        private bool _rateChanged;
        private bool _rateIncreased;
        private Tween _rateFallback;
        private BoostService _boostService;

        public void Initialize(IEventBus eventBus, ZoneService zoneService, BoostService boostService, string activeZoneId)
        {
            _eventBus = eventBus;
            _zoneService = zoneService;
            _boostService = boostService;
            _activeZoneId = activeZoneId;

            _currencyLabel = _currencyText != null ? _currencyText.GetComponent<AnimatedLabel>() : null;
            _rateLabel = _rateText != null ? _rateText.GetComponent<AnimatedLabel>() : null;

            _eventBus.Subscribe<CurrencyChangedEvent>(OnCurrencyChanged);
            _eventBus.Subscribe<GenerationRateChangedEvent>(OnGenerationRateChanged);
            _eventBus.Subscribe<ChainStepEvent>(OnChainStep);
            _eventBus.Subscribe<CardSelectedEvent>(OnCardSelected);
            _eventBus.Subscribe<ActiveZoneChangedEvent>(OnActiveZoneChanged);
            _eventBus.Subscribe<BoostStateChangedEvent>(OnBoostStateChanged);
            
            if (_adBoostButton != null)
                _adBoostButton.Initialize(_boostService);

            RefreshUI();
        }

        private void OnDestroy()
        {
            _rateFallback?.Kill();

            if (_eventBus != null)
            {
                _eventBus.Unsubscribe<CurrencyChangedEvent>(OnCurrencyChanged);
                _eventBus.Unsubscribe<GenerationRateChangedEvent>(OnGenerationRateChanged);
                _eventBus.Unsubscribe<ChainStepEvent>(OnChainStep);
                _eventBus.Unsubscribe<CardSelectedEvent>(OnCardSelected);
                _eventBus.Unsubscribe<ActiveZoneChangedEvent>(OnActiveZoneChanged);
                _eventBus.Unsubscribe<BoostStateChangedEvent>(OnBoostStateChanged);
            }
        }

        public void SetBoost(bool active)
        {
            _currencyLabel?.SetBoost(active);
            _rateLabel?.SetBoost(active);
        }

        private void OnActiveZoneChanged(ActiveZoneChangedEvent evt)
        {
            _activeZoneId = evt.ActiveZoneId;
            _selectedCardId = Guid.Empty;
            RefreshUI();
        }

        private void OnCurrencyChanged(CurrencyChangedEvent evt)
        {
            if (evt.ZoneId != _activeZoneId)
                return;

            bool spent = _hasLastBalance && IsGreater(_lastBalance, evt.NewBalance);

            _lastBalance = evt.NewBalance;
            _hasLastBalance = true;

            Show(_currencyText, _currencyLabel, FormatMoney(evt.NewBalance),
                spent ? LabelFlash.Spend : LabelFlash.None);
        }

        private void OnGenerationRateChanged(GenerationRateChangedEvent evt)
        {
            if (evt.ZoneId != _activeZoneId)
                return;

            _targetRate = evt.NewRate * _boostService.CurrentMultiplier;
            _rateChanged = !_targetRate.Equals(_settledRate);
            _rateIncreased = _rateChanged && IsGreater(_targetRate, _settledRate);

            if (_selectedCardId != Guid.Empty) UpdateInfoText();

            if (!_rateChanged)
                return;

            _rateFallback?.Kill();
            _rateFallback = DOVirtual.DelayedCall(_chainWaitSeconds, () =>
            {
                Show(_rateText, _rateLabel, FormatRate(FormatRateNumber(_targetRate)));
                _settledRate = _targetRate;
                _rateChanged = false;
            }).SetLink(gameObject);
        }

        private void OnChainStep(ChainStepEvent evt)
        {
            if (evt.ZoneId != _activeZoneId)
                return;

            if (!_rateChanged)
                return;

            _rateFallback?.Kill();

            string number = FormatRateNumber(_targetRate);
            int count = number.Length;

            if (!evt.IsFinal)
            {
                float progress = (evt.Step + 1f) / Mathf.Max(1, evt.StepCount);
                count = Mathf.Clamp(Mathf.CeilToInt(number.Length * progress), 1, number.Length);

                if (count < number.Length && number[count - 1] == '.')
                    count++;
            }

            LabelFlash flash = LabelFlash.None;
            if (_rateIncreased)
                flash = evt.IsFinal ? LabelFlash.GainFinal : LabelFlash.Gain;

            Show(_rateText, _rateLabel, FormatRate(number.Substring(0, count)), flash);

            if (evt.IsFinal)
            {
                _settledRate = _targetRate;
                _rateChanged = false;
            }
        }

        private void OnCardSelected(CardSelectedEvent evt)
        {
            _selectedCardId = evt.CardInstanceId;
            UpdateInfoText();
        }

        private void UpdateInfoText()
        {
            if (_cardInfoOverlay == null) return;

            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null) return;

            CardInstance selectedCard = zone.CardInventory.Find(c => c.InstanceId == _selectedCardId);
            bool isInInventory = selectedCard != null;

            if (!isInInventory)
            {
                foreach (var cell in zone.Board.Cells.Values)
                {
                    if (cell.OccupiedCard != null && cell.OccupiedCard.InstanceId == _selectedCardId)
                    {
                        selectedCard = cell.OccupiedCard;
                        break;
                    }
                }
            }

            if (selectedCard == null)
            {
                _cardInfoOverlay.SetActive(false);
                return;
            }

            _cardInfoOverlay.SetActive(true);

            if (_cardNameRarityText != null)
                _cardNameRarityText.text = $"{selectedCard.Definition.DisplayName}\n{selectedCard.Definition.Tier}";

            if (_cardDescriptionText != null)
                _cardDescriptionText.text = selectedCard.Definition.Description;

            if (_cardStatsText != null)
            {
                string baseDesc = "";
                foreach (var effect in selectedCard.Definition.Effects)
                {
                    if (effect is FlatGenerationEffect flat)
                        baseDesc += $"{flat.BaseAmount.ToString(2)} ";
                    else if (effect is PercentageGenerationEffect perc)
                        baseDesc += $"+{perc.Percentage * 100}% ";
                    else if (effect is ModifyingEffect mod)
                        baseDesc += $"{(mod.SignedMagnitude > 0 ? "+" : "")}{mod.SignedMagnitude} ";
                }

                if (string.IsNullOrWhiteSpace(baseDesc)) baseDesc = "0";

                CurrencyValue displayEffective = isInInventory ? CurrencyValue.Zero : selectedCard.EffectiveValue;
                _cardStatsText.text = $"Base: {baseDesc.Trim()}\nEffective: {displayEffective.ToString(2)}";
            }
        }

        private void RefreshUI()
        {
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone == null) return;

            _rateFallback?.Kill();
            
            CurrencyValue effectiveRate = zone.GenerationRate * _boostService.CurrentMultiplier;

            _lastBalance = zone.Wallet.Balance;
            _hasLastBalance = true;
            _targetRate = effectiveRate;
            _settledRate = effectiveRate;
            _rateChanged = false;
            _rateIncreased = false;

            Show(_currencyText, _currencyLabel, FormatMoney(zone.Wallet.Balance));
            Show(_rateText, _rateLabel, FormatRate(FormatRateNumber(effectiveRate)));
            UpdateInfoText();
        }

        private void OnBoostStateChanged(BoostStateChangedEvent evt)
        {
            SetBoost(evt.IsActive);
            
            Zone zone = _zoneService.GetZone(_activeZoneId);
            if (zone != null)
            {
                CurrencyValue effectiveRate = zone.GenerationRate * _boostService.CurrentMultiplier;
                Show(_rateText, _rateLabel, FormatRate(FormatRateNumber(effectiveRate)));
            }
        }

        private string FormatMoney(CurrencyValue value) => $"{_currencyPrefix}{value}";
        private static string FormatRateNumber(CurrencyValue rate) => rate.ToString(2);

        private static bool IsGreater(CurrencyValue a, CurrencyValue b)
            => !a.Equals(b) && CurrencyValue.Max(a, b).Equals(a);

        private static void Show(TextMeshProUGUI text, AnimatedLabel label, string value,
            LabelFlash flash = LabelFlash.None)
        {
            if (label != null) label.SetValue(value, flash);
            else if (text != null) text.text = value;
        }
        
        private static readonly Dictionary<string, string> FullUnitNames = new()
        {
            { "K", "Thousand" },
            { "M", "Million" },
            { "B", "Billion" },
            { "T", "Trillion" },
            { "Qa", "Quadrillion" },
            { "Qi", "Quintillion" },
            { "Sx", "Sextillion" },
            { "Sp", "Septillion" },
            { "Oc", "Octillion" },
            { "No", "Nonillion" },
            { "Dc", "Decillion" },
            { "Ud", "Undecillion" },
            { "Dd", "Duodecillion" },
            { "Td", "Tredecillion" },
            { "Qad", "Quattuordecillion" },
            { "Qid", "Quindecillion" },
            { "Sxd", "Sexdecillion" },
            { "Spd", "Septendecillion" },
            { "Ocd", "Octodecillion" },
            { "Nod", "Novemdecillion" },
            { "Vg", "Vigintillion" }
        };

        private string FormatRate(string number)
        {
            int suffixStart = number.Length;
            while (suffixStart > 0 && char.IsLetter(number[suffixStart - 1]))
                suffixStart--;

            string digits = number.Substring(0, suffixStart);
            string suffix = number.Substring(suffixStart);
            string fullUnit = suffix.Length > 0 && FullUnitNames.TryGetValue(suffix, out string name)
                ? name
                : suffix;

            return $"<size={_rateNumberSizePercent}%>+{digits}</size>\n{fullUnit} per second";
        }
    }
}