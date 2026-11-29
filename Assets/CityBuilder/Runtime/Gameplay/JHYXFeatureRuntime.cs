using UnityEngine;

namespace CityBuilder
{
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    public sealed class JHYXFeatureRuntime : MonoBehaviour
    {
        private ARWeatherVFX weatherVfx;
        private ARPlacement.HorizontalPlacementController placement;
        private float nextGroundUpdate;
        private void Awake()
        {
            if (!GetComponent<JHYXMultiModelClassifier>()) gameObject.AddComponent<JHYXMultiModelClassifier>();
            if (!GetComponent<ARWeatherHUD>()) gameObject.AddComponent<ARWeatherHUD>();
            if (!GetComponent<JHYXFeatureOverlay>()) gameObject.AddComponent<JHYXFeatureOverlay>();
            weatherVfx = GetComponent<ARWeatherVFX>();
            var recognition = GetComponent<CityRecognitionController>();
            placement = recognition ? recognition.Placement : null;
        }

        private void LateUpdate()
        {
            if (!weatherVfx || !placement) return;
            weatherVfx.BindCamera(placement.CollectionCamera);
            if (Time.unscaledTime < nextGroundUpdate) return;
            nextGroundUpdate = Time.unscaledTime + .25f;
            if (placement.TrackingReady && placement.IsPlaced && placement.Square)
                weatherVfx.SetGroundPlane(placement.Square.position, placement.Square.up);
            else if (placement.TryCollectionGround(new Vector2(.5f, .5f), out var point) && placement.ContentRoot)
                weatherVfx.SetGroundPlane(placement.ContentRoot.TransformPoint(point), placement.ContentRoot.up);
            else weatherVfx.ClearGroundPlane();
        }
    }
}
