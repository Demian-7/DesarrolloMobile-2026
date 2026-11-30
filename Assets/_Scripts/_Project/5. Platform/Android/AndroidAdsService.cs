using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Foundation;
using GoogleMobileAds.Api;
using UnityEngine;

namespace Game.Platform.Android
{
    public class AndroidAdsService : IAdsService, IDisposable
    {
        private readonly string _rewardedAdUnitId;
        private readonly SynchronizationContext _unityContext;

        private RewardedAd _rewardedAd;
        private bool _isLoading;
        private TaskCompletionSource<bool> _activeShowTcs;
        private bool _earnedReward;

        public bool IsRewardedAdReady =>
            _rewardedAd != null &&
            _rewardedAd.CanShowAd() &&
            _activeShowTcs == null;

        public AndroidAdsService(string rewardedAdUnitId)
        {
            _rewardedAdUnitId = rewardedAdUnitId;
            _unityContext = SynchronizationContext.Current;

            MobileAds.RaiseAdEventsOnUnityMainThread = true;

            MobileAds.Initialize(_ =>
            {
                Debug.Log("[AndroidAdsService] Google Mobile Ads initialized.");
                LoadRewardedAd();
            });
        }

        private void LoadRewardedAd()
        {
            if (_isLoading) return;
            _isLoading = true;

            if (_rewardedAd != null)
            {
                _rewardedAd.Destroy();
                _rewardedAd = null;
            }

            var request = new AdRequest();
            RewardedAd.Load(_rewardedAdUnitId, request, (RewardedAd ad, LoadAdError error) =>
            {
                _isLoading = false;

                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[AndroidAdsService] Failed to load rewarded ad: {error}");
                    RetryLoadAfterDelay();
                    return;
                }

                _rewardedAd = ad;
                RegisterRewardedEvents(_rewardedAd);
                Debug.Log("[AndroidAdsService] Rewarded ad loaded.");
            });
        }

        public Task<bool> TryShowRewardedAdAsync()
        {
            if (!IsRewardedAdReady)
                return Task.FromResult(false);

            _earnedReward = false;
            _activeShowTcs = new TaskCompletionSource<bool>();

            _rewardedAd.Show(reward =>
            {
                _earnedReward = true;
                Debug.Log($"[AndroidAdsService] Reward earned: {reward.Amount}");
            });

            return _activeShowTcs.Task;
        }
        
        private async void RetryLoadAfterDelay()
        {
            await Task.Delay(5000);
            if (_unityContext != null && SynchronizationContext.Current != _unityContext)
                _unityContext.Post(_ => LoadRewardedAd(), null);
            else
                LoadRewardedAd();
        }

        private void RegisterRewardedEvents(RewardedAd ad)
        {
            ad.OnAdFullScreenContentClosed += () =>
            {
                Debug.Log("[AndroidAdsService] Rewarded ad closed.");
                CompleteShow(_earnedReward);
            };

            ad.OnAdFullScreenContentFailed += error =>
            {
                Debug.LogWarning($"[AndroidAdsService] Failed to show rewarded ad: {error}");
                CompleteShow(false);
            };
        }

        private void CompleteShow(bool rewarded)
        {
            void Finish()
            {
                if (_rewardedAd != null)
                {
                    _rewardedAd.Destroy();
                    _rewardedAd = null;
                }

                var tcs = _activeShowTcs;
                _activeShowTcs = null;

                tcs?.TrySetResult(rewarded);

                LoadRewardedAd();
            }

            if (_unityContext != null && SynchronizationContext.Current != _unityContext)
                _unityContext.Post(_ => Finish(), null);
            else
                Finish();
        }

        public void Dispose()
        {
            _rewardedAd?.Destroy();
            _rewardedAd = null;
        }
    }
}