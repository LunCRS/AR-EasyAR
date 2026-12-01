#if UNITY_EDITOR
using DA_Assets.UCC.Extensions;
using DA_Assets.UCC.Model;
using DA_Assets.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

#if UIFX_EXISTS
using ChocDino.UIFX;
#endif

#if TextMeshPro && UIFX_TMP_EXISTS
using TMPro;
#endif

namespace DA_Assets.UCC.Drawers.CanvasDrawers
{
    [Serializable]
    public class UIFXEffectsDrawer : FcuBase
    {
        public void Draw(Node fobject)
        {
#if UIFX_EXISTS
            if (fobject.Data?.GameObject == null)
                return;

            GameObject target = fobject.Data.GameObject;
            var filters = new List<FilterBase>();

            if (!monoBeh.CanUseUIFX(fobject) ||
                fobject.IsDownloadableType() ||
                !target.TryGetComponent(out Graphic _))
            {
                Clear(target);
                SyncTextStack(target, filters);
                return;
            }

            SyncGradient(target, fobject, filters);
            SyncOutline(target, fobject, filters);
            SyncShadows(target, fobject, filters);
            SyncBlur(target, fobject, filters);
            SyncTextStack(target, filters);
#endif
        }

#if UIFX_EXISTS
        private void SyncGradient(GameObject target, Node fobject, List<FilterBase> filters)
        {
            FGraphic graphic = fobject.Data.Graphic;
            bool required = monoBeh.GraphicHelpers.CanDrawVisualEffectsWithUIFX(fobject, graphic)
                && graphic.Fill.HasGradient
                && graphic.Fill.GradientPaint.Type == PaintType.GRADIENT_LINEAR;

            FillGradientFilter filter = EnsureSingle<FillGradientFilter>(target, required);
            if (filter == null)
                return;

            BeginSync(filter, FilterExpand.None);
            filter.Shape = GradientShape.Linear;
            filter.LinearAngle = ToUIFXLinearAngle(graphic.Fill.GradientPaint);
            filter.Gradient = ToUnityGradient(graphic.Fill.GradientPaint);
            filter.LerpMode = GradientLerp.Linear;
            filter.ColorSpace = GradientColorSpace.Linear;
            filter.WrapMode = GradientWrap.Clamp;
            filter.Dither = 0f;
            filter.FillSpace = FillSpace.Geometry;
            filter.Repeat = 1f;
            filter.RepeatCenter = 0.5f;
            filter.Offset = 0f;
            filter.ScrollSpeed = 0f;
            filter.Scroll = 0f;
            filter.BlendMode = FillBlendMode.Replace;
            filter.BlendModeForceGammaSpace = false;
            filter.EndPropertyChange();
            filters.Add(filter);
        }

        private void SyncOutline(GameObject target, Node fobject, List<FilterBase> filters)
        {
            FGraphic graphic = fobject.Data.Graphic;
            bool required = monoBeh.GraphicHelpers.CanDrawVisualEffectsWithUIFX(fobject, graphic)
                && graphic.HasStroke
                && fobject.IndividualStrokeWeights.IsDefault()
                && (graphic.Stroke.HasSolid ||
                    graphic.Stroke.HasGradient &&
                    graphic.Stroke.GradientPaint.Type == PaintType.GRADIENT_LINEAR);

            OutlineFilter filter = EnsureSingle<OutlineFilter>(target, required);
            if (filter == null)
                return;

            BeginSync(filter, FilterExpand.Expand);
            filter.Method = OutlineMethod.DistanceMap;
            filter.DistanceShape = DistanceShape.Circle;
            filter.Direction = ToOutlineDirection(graphic.Stroke.Align);
            filter.Size = graphic.Stroke.Align == StrokeAlign.CENTER
                ? graphic.Stroke.Weight * 0.5f
                : graphic.Stroke.Weight;
            filter.Blur = 0f;
            filter.Softness = 0f;
            filter.SourceAlpha = graphic.HasFill ? 1f : 0f;

            if (graphic.Stroke.HasGradient)
            {
                filter.FillMode = OutlineFillMode.Gradient;
                filter.Color = Color.white;
                filter.Gradient = ToUnityGradient(graphic.Stroke.GradientPaint);
                filter.GradientResolution = 128;
                filter.GradientLinearAngle = ToUIFXLinearAngle(graphic.Stroke.GradientPaint);
            }
            else
            {
                filter.FillMode = OutlineFillMode.Color;
                filter.Color = graphic.Stroke.SolidPaint.Color;
            }

            filter.EndPropertyChange();
            filters.Add(filter);
        }

        private void SyncShadows(GameObject target, Node fobject, List<FilterBase> filters)
        {
            List<Effect> effects = monoBeh.CanDrawUIFXShadow(fobject)
                ? fobject.Effects.Where(x => x.IsVisible() && x.IsShadowType()).ToList()
                : new List<Effect>();
            List<DropShadowFilter> components = EnsureCount<DropShadowFilter>(target, effects.Count);

            for (int i = 0; i < effects.Count; i++)
            {
                Effect effect = effects[i];
                DropShadowFilter filter = components[i];
                BeginSync(filter, FilterExpand.Expand);
                filter.Mode = effect.Type == EffectType.INNER_SHADOW
                    ? DropShadowMode.Inset
                    : DropShadowMode.Default;
                filter.Downsample = Downsample.Auto;
                filter.Angle = ShadowDrawer.ToUIFXAngle(effect.Offset);
                filter.Distance = effect.Offset.magnitude;
                filter.Blur = effect.Radius;
                filter.Spread = effect.Spread.ToFloat();
                filter.Hardness = 1f;
                filter.SourceAlpha = 1f;
                filter.Color = ShadowDrawer.GetEffectColor(effect);
                filter.EndPropertyChange();
                filters.Add(filter);
            }
        }

        private void SyncBlur(GameObject target, Node fobject, List<FilterBase> filters)
        {
            List<Effect> effects = monoBeh.CanDrawUIFXLayerBlur(fobject)
                ? fobject.Effects.Where(x => x.IsVisible() && x.Type == EffectType.LAYER_BLUR).ToList()
                : new List<Effect>();
            List<BlurFilter> components = EnsureCount<BlurFilter>(target, effects.Count);

            for (int i = 0; i < effects.Count; i++)
            {
                BlurFilter filter = components[i];
                BeginSync(filter, FilterExpand.Expand);
                filter.Algorithm = BlurAlgorithm.Gaussian;
                filter.Downsample = Downsample.Auto;
                filter.BlurAxes2D = BlurAxes2D.Default;
                filter.Blur = effects[i].Radius;
                filter.ApplyAlphaCurve = false;
                filter.EndPropertyChange();
                filters.Add(filter);
            }
        }

        private static void BeginSync(FilterBase filter, FilterExpand expand)
        {
            filter.enabled = true;
            filter.BeginPropertyChange();
            filter.Strength = 1f;
            filter.UserScale = 1f;
            filter.RenderSpace = FilterRenderSpace.Canvas;
            filter.Expand = expand;
        }

        private static T EnsureSingle<T>(GameObject target, bool required) where T : Component
        {
            List<T> items = EnsureCount<T>(target, required ? 1 : 0);
            return items.Count == 0 ? null : items[0];
        }

        private static List<T> EnsureCount<T>(GameObject target, int count) where T : Component
        {
            var items = target.GetComponents<T>().ToList();

            while (items.Count < count)
                items.Add(target.AddComponent<T>());

            for (int i = items.Count - 1; i >= count; i--)
            {
                UnityEngine.Object.DestroyImmediate(items[i]);
                items.RemoveAt(i);
            }

            return items;
        }

        private static void Clear(GameObject target)
        {
            EnsureCount<FillGradientFilter>(target, 0);
            EnsureCount<OutlineFilter>(target, 0);
            EnsureCount<DropShadowFilter>(target, 0);
            EnsureCount<BlurFilter>(target, 0);
        }

        private static Gradient ToUnityGradient(Paint paint)
        {
            var gradient = new Gradient { mode = GradientMode.Blend };
            GradientColorKey[] colors = paint.ToGradientColorKeys().Take(8).ToArray();
            float opacity = paint.Opacity ?? 1f;
            GradientAlphaKey[] alphas = paint.ToGradientAlphaKeys()
                .Take(8)
                .Select(x => new GradientAlphaKey(x.alpha * opacity, x.time))
                .ToArray();

            if (colors.Length > 0 && alphas.Length > 0)
                gradient.SetKeys(colors, alphas);

            return gradient;
        }

        internal static float ToUIFXLinearAngle(Paint paint)
        {
            if (paint.GradientHandlePositions.IsEmpty() || paint.GradientHandlePositions.Count < 2)
                return 0f;

            Vector2 direction = paint.GradientHandlePositions[1] - paint.GradientHandlePositions[0];
            float angle = Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg;
            return (angle + 360f) % 360f;
        }

        private static OutlineDirection ToOutlineDirection(StrokeAlign align)
        {
            switch (align)
            {
                case StrokeAlign.INSIDE:
                    return OutlineDirection.Inside;
                case StrokeAlign.CENTER:
                    return OutlineDirection.Both;
                default:
                    return OutlineDirection.Outside;
            }
        }

        private static void SyncTextStack(GameObject target, List<FilterBase> filters)
        {
#if TextMeshPro && UIFX_TMP_EXISTS
            bool isTextMeshPro = target.TryGetComponent(out TextMeshProUGUI _);
            FilterStackTextMeshPro stack = EnsureSingle<FilterStackTextMeshPro>(
                target,
                isTextMeshPro && filters.Count > 0);

            if (stack != null)
                stack.Filters = filters;
#endif
        }
#endif
    }
}
#endif
