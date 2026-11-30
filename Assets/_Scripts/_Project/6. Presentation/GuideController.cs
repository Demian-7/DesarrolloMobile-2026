using Game.Foundation;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation
{
    public class GuideController : MonoBehaviour
    {
        [Header("Guide Overlay & Navigation")]
        [Tooltip("The semi-transparent black overlay containing all callout texts.")]
        [SerializeField] private GameObject _guideOverlay;
        [Tooltip("The always-visible HUD button (e.g. '?') that toggles the guide.")]
        [SerializeField] private Button _openGuideButton;
        [Tooltip("Optional 'X' button, or a Button component on the black overlay itself to tap-anywhere-to-close.")]
        [SerializeField] private Button _closeGuideButton;

        private IEventBus _eventBus;

        public void Initialize(IEventBus eventBus)
        {
            _eventBus = eventBus;

            if (_openGuideButton != null)
                _openGuideButton.onClick.AddListener(ToggleGuide);

            if (_closeGuideButton != null)
                _closeGuideButton.onClick.AddListener(CloseGuide);

            if (_guideOverlay != null)
                _guideOverlay.SetActive(false);

            _eventBus.Subscribe<UIPanelOpenedEvent>(OnOtherPanelOpened);
            
            CloseGuide();
        }

        private void OnDestroy()
        {
            if (_eventBus != null)
                _eventBus.Unsubscribe<UIPanelOpenedEvent>(OnOtherPanelOpened);

            if (_openGuideButton != null) _openGuideButton.onClick.RemoveListener(ToggleGuide);
            if (_closeGuideButton != null) _closeGuideButton.onClick.RemoveListener(CloseGuide);
        }

        private void ToggleGuide()
        {
            if (_guideOverlay == null) return;

            bool newState = !_guideOverlay.activeSelf;
            _guideOverlay.SetActive(newState);

            if (newState)
                _eventBus.Publish(new UIPanelOpenedEvent(this));
        }

        private void CloseGuide()
        {
            if (_guideOverlay != null)
                _guideOverlay.SetActive(false);
        }

        private void OnOtherPanelOpened(UIPanelOpenedEvent evt)
        {
            if (evt.Sender != (object)this)
                CloseGuide();
        }
    }
}