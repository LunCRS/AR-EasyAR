using UnityEngine;

namespace CityBuilder
{
    // A view never owns a building or changes a slot. CityModel owns all transactions.
    public sealed class BuildingView : MonoBehaviour
    {
        public int Id { get; private set; }
        private Renderer[] renderers;
        private Collider[] colliders;
        private MaterialPropertyBlock block;
        private Vector3 startPosition, destination;
        private float startScale, targetScale, startedAt, duration;
        private bool animating, initialized, revealScheduled, revealStarted, collectibleIdle;
        private float revealAt, revealDuration, collectPhase;
        private bool delayedCollectibleReveal;
        private BuildingLocation location;
        private Quaternion initialLocalRotation;
        private BuildingOutline outline;
        private NormalizedBuilding normalized;
        private BuildingStackSupports stackSupports;
        private Material primaryMaterial;
        public bool CanInteract { get; private set; }
        public bool IsEntrancePlaying => revealScheduled || revealStarted;

        public void Initialize(int id)
        {
            Id = id;
            initialLocalRotation = transform.localRotation;
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            block = new MaterialPropertyBlock();
            normalized = GetComponent<NormalizedBuilding>();
            if (!normalized)
            {
                // Legacy architecture uses the original shading with hue alignment.
                foreach (var renderer in renderers)
                {
                    if (BuildingFeedbackGeometry.IsGround(renderer.name) || renderer.name.StartsWith("Roof") ||
                        renderer.name.StartsWith("Window") || renderer.name.StartsWith("Water")) continue;
                    if (!primaryMaterial)
                        primaryMaterial = new Material(renderer.sharedMaterial)
                        {
                            name = "Legacy architecture",
                            shader = Resources.Load<Shader>("CityBuilderFeedback/BuildingHueSurface"),
                            hideFlags = HideFlags.DontSave
                        };
                    renderer.sharedMaterial = primaryMaterial;
                }
            }
        }
        public void Sync(BuildingRecord record, Vector3 position, float scale, CityBuilderSettings settings, bool instant, bool canMove,
            bool supportedFromBelow = false)
        {
            var previousLocation = location;
            if (previousLocation == BuildingLocation.Collectible && record.Location != BuildingLocation.Collectible)
                transform.localRotation = initialLocalRotation;
            CanInteract = canMove && !record.IsBase && record.Location != BuildingLocation.Overflow && record.Location != BuildingLocation.Dragging;
            foreach (var collider in colliders) collider.enabled = record.Location != BuildingLocation.Overflow && record.Location != BuildingLocation.Dragging;
            foreach (var renderer in renderers)
            {
                bool footing = normalized ? normalized.IsGround(renderer) : BuildingFeedbackGeometry.IsGround(renderer.name);
                bool visible = record.Location != BuildingLocation.Overflow &&
                    !(record.Location == BuildingLocation.Collectible && revealScheduled && !revealStarted) &&
                    !(footing && record.Location == BuildingLocation.City && record.Grid.y > 0 && !supportedFromBelow);
                renderer.enabled = visible;
                if (normalized) continue;
                Color color = record.IsBase ? settings.BaseColor : record.Color;
                if (renderer.name.StartsWith("Roof")) color = Color.Lerp(color, settings.PaletteOrnament, .25f);
                else if (renderer.name.StartsWith("Footing") || renderer.name.StartsWith("GroundTile")) color = Color.Lerp(color, settings.PaletteFoundation, .55f);
                else if (renderer.name.StartsWith("Window")) color = Color.Lerp(color, settings.PaletteWater, .55f);
                if (renderer.name.StartsWith("Water")) color = settings.PaletteWater;
                renderer.GetPropertyBlock(block);
                if (renderer.sharedMaterial == primaryMaterial)
                    MonumentColorPaletteAdapter.Apply(renderer, 0, color, block, settings.MonumentPalette);
                else
                {
                    block.SetColor("_Color", CityBuilderSettings.LimitBuildingSaturation(color));
                    renderer.SetPropertyBlock(block);
                }
            }
            if (normalized) normalized.Tint(record.Color, settings.MonumentPalette);
            if (record.Location == BuildingLocation.Dragging)
            {
                animating = false; collectibleIdle = false; location = record.Location; return;
            }
            if (revealScheduled) return;
            if (!initialized || location != record.Location || destination != position || !Mathf.Approximately(targetScale, scale))
            {
                startPosition = transform.localPosition; startScale = transform.localScale.x;
                destination = position; targetScale = scale; startedAt = Time.unscaledTime;
                duration = record.Location == BuildingLocation.City ? settings.SnapDuration : settings.InventoryDuration;
                location = record.Location; initialized = true;
                animating = !instant && record.Location != BuildingLocation.Overflow;
                if (!animating) Finish();
            }
        }
        private void Update()
        {
            if (revealScheduled)
            {
                if (Time.unscaledTime < revealAt) return;
                revealScheduled = false; revealStarted = true; revealAt = Time.unscaledTime;
                if (delayedCollectibleReveal)
                    foreach (var renderer in renderers) renderer.enabled = renderer.name.StartsWith("Water") || renderer.gameObject.activeInHierarchy;
                transform.localScale = Vector3.zero; startedAt = Time.unscaledTime;
                if (delayedCollectibleReveal) collectPhase = Time.unscaledTime;
            }
            if (revealStarted)
            {
                float revealProgress = Mathf.Clamp01((Time.unscaledTime - startedAt) / revealDuration);
                float revealScale = CityPopAnimation.Evaluate(revealProgress);
                transform.localScale = Vector3.one * (targetScale * revealScale);
                if (revealProgress >= 1)
                {
                    revealStarted = false;
                    if (delayedCollectibleReveal) collectibleIdle = true;
                }
                return;
            }
            if (collectibleIdle)
            {
                float bob = Mathf.Sin((Time.unscaledTime - collectPhase) * 2.5f) * .065f * targetScale;
                transform.localPosition = destination + Vector3.up * bob;
                transform.Rotate(transform.parent ? transform.parent.up : Vector3.up, 38f * Time.unscaledDeltaTime, Space.World);
            }
            if (!animating) return;
            float t = duration <= 0 ? 1 : Mathf.Clamp01((Time.unscaledTime - startedAt) / duration);
            float eased = location == BuildingLocation.City ? t * t * (3 - 2 * t) : 1f - Mathf.Pow(1f - t, 3);
            transform.localPosition = Vector3.Lerp(startPosition, destination, eased);
            transform.localScale = Vector3.one * Mathf.Lerp(startScale, targetScale, eased);
            if (t >= 1) Finish();
        }

        public void PlayEntrance(float delay, float popDuration, bool collectible)
        {
            animating = false; collectibleIdle = false; revealScheduled = true; revealStarted = false;
            delayedCollectibleReveal = collectible; revealAt = Time.unscaledTime + delay;
            revealDuration = popDuration; transform.localScale = Vector3.zero;
            if (collectible) foreach (var renderer in renderers) renderer.enabled = false;
        }
        private void Finish()
        {
            transform.localPosition = destination; transform.localScale = Vector3.one * targetScale; animating = false;
        }
        public void SetDraggingScale(float scale) { animating = false; transform.localScale = Vector3.one * scale; }

        public void SetStackSupports(bool visible, Color primary, UnityEngine.Object palette = null)
        {
            if (visible && !stackSupports)
            {
                var child = new GameObject("Four corner bamboo supports");
                child.layer = gameObject.layer;
                child.transform.SetParent(transform, false);
                stackSupports = child.AddComponent<BuildingStackSupports>();
            }
            if (!stackSupports) return;
            stackSupports.gameObject.SetActive(visible);
            if (visible) stackSupports.SetColor(primary, palette);
        }

        private void OnDestroy() => BuildingFeedbackGeometry.Dispose(primaryMaterial);
        public void SetHighlight(Color? color)
        {
            if (!outline && color.HasValue)
            {
                outline = gameObject.AddComponent<BuildingOutline>();
                outline.Initialize(renderers);
            }
            if (outline) outline.SetColor(color);
        }
    }
}
