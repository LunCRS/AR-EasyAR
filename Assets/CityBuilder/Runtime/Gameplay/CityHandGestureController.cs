using UnityEngine;

namespace CityBuilder
{
    [DefaultExecutionOrder(-40)]
    public sealed class CityHandGestureController : MonoBehaviour
    {
        public HandTrackingService Hands;
        public HandInteractionController Interaction;
        public CityGameController Game;
        public EasyARCityBridge Bridge;
        public bool WaitingForOpenPalm { get; private set; }

        private long processed = -1;
        private float fistStartedAt = -1f;
        private float revealLastSampleTime = -1f;

        public void Bind(EasyARCityBridge bridge)
        {
            Bridge = bridge;
            Interaction = bridge ? bridge.Interaction : null;
            Hands = Interaction ? Interaction.Hands : null;
            Game = bridge ? bridge.Game : null;
        }

        private void LateUpdate()
        {
            if (!Bridge || !Game || !Hands) return;
            if (Game.QuickCollectionActive || Game.UIOverlayOpen)
            {
                ResetRevealGesture();
                Game.SetSpecialGestureActive(false);
                return;
            }
            if (Interaction && Interaction.DebugInputBlocked)
            {
                ResetRevealGesture();
                Game.SetSpecialGestureActive(false);
                return;
            }
            if (Bridge.WaitingForReveal && Game.Ready)
            {
                Game.SetSpecialGestureActive(true);
                ProcessRevealGesture();
                return;
            }

            ResetRevealGesture();
            Game.SetSpecialGestureActive(false);
        }

        private void ProcessRevealGesture()
        {
            if (!Hands.Valid)
            {
                if (!WaitingForOpenPalm) fistStartedAt = -1f;
                processed = Hands.Sequence;
                return;
            }
            if (Hands.Sequence == processed) return;
            processed = Hands.Sequence;
            float now = Hands.LastResultTime;
            if (revealLastSampleTime >= 0 && now - revealLastSampleTime > .25f && !WaitingForOpenPalm)
                fistStartedAt = -1f;
            revealLastSampleTime = now;

            if (WaitingForOpenPalm)
            {
                if (HandGestureState.IsOpenPalm(Hands.GesturePoints))
                {
                    ResetRevealGesture();
                    Game.SetSpecialGestureActive(false);
                    Bridge.CompleteRevealGesture();
                    processed = Hands.Sequence;
                }
                return;
            }

            if (!Hands.IsPalmUpFist(Game.InteractionCamera, Game.WorldRoot.up, Game.Settings.PalmUpMinimumAlignment))
            { fistStartedAt = -1f; return; }
            if (fistStartedAt < 0) fistStartedAt = now;
            if (now - fistStartedAt >= Mathf.Max(.1f, Game.Settings.RevealFistHoldSeconds)) WaitingForOpenPalm = true;
        }

        public void ResetRevealGesture()
        {
            WaitingForOpenPalm = false;
            fistStartedAt = -1f;
            revealLastSampleTime = -1f;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                ResetRevealGesture();
                if (Game) Game.SetSpecialGestureActive(false);
            }
        }

        private void OnDisable()
        {
            ResetRevealGesture();
            if (Game) Game.SetSpecialGestureActive(false);
        }
    }
}
