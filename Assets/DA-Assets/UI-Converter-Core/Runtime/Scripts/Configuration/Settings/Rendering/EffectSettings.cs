#if UNITY_EDITOR
using System;
using UnityEngine;

namespace DA_Assets.UCC.Model
{
    [Serializable]
    public class EffectSettings : FcuBase
    {
        [SerializeField] BlurComponent blurComponent = BlurComponent.Baked;
        public BlurComponent BlurComponent
        {
            get => blurComponent;
            set => blurComponent = value;
        }

        [SerializeField] VisualEffectComponent visualEffectComponent = VisualEffectComponent.Default;
        public VisualEffectComponent VisualEffectComponent
        {
            get => visualEffectComponent;
            set => visualEffectComponent = value;
        }
    }
}
#endif
