using UnityEngine;

namespace Game.Platform.Android
{
    public enum AdsMode
    {
        Mock,
        TestAds,
        Production
    }
    
    [CreateAssetMenu(menuName = "IdleGenerator/Config/Ads Config")]
    public class AdsConfig : ScriptableObject
    {
        public AdsMode Mode = AdsMode.Mock;
        
        [Header("Mock Settings")]
        public int SimulatedAdMs = 1000;
        
        [Header("Android Ad Unit IDs")]
        public string TestRewardedAdUnitId = "";
        public string ProductionRewardedAdUnitId = "";
        
        public string ActiveRewardedAdUnitId => Mode == AdsMode.Production
            ? ProductionRewardedAdUnitId
            : TestRewardedAdUnitId;
    }
}