using Game.Foundation;
using UnityEngine;

namespace Game.Presentation
{
    [RequireComponent(typeof(AudioSource))]
    public class PlaySound : MonoBehaviour
    {
        [SerializeField] private AudioClip _clip;

        private IEventBus _eventBus;
        private AudioSource _audioSource;
        
        public void Initialize(IEventBus eventBus)
        {
            _eventBus = eventBus;
            _audioSource = GetComponent<AudioSource>();

            _eventBus.Subscribe<CardPlacedEvent>(OnCardPlaced);
        }

        private void OnDestroy()
        {
            _eventBus.Unsubscribe<CardPlacedEvent>(OnCardPlaced);
        }

        private void OnCardPlaced(CardPlacedEvent _)
        {
            _audioSource.clip = _clip;
            _audioSource.PlayOneShot(_clip);
        }
    }
}