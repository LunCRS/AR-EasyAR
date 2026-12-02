using DA_Assets.DAI;
using DA_Assets.Logging;
using UnityEngine;
using UnityEngine.UIElements;

#pragma warning disable CS0649

namespace DA_Assets.UCC
{
    internal class EffectsTab : MonoBehaviourLinkerEditor<FcuSettingsWindow, ConverterBase>
    {
        public VisualElement Draw()
        {
            var root = new VisualElement();
            UIHelpers.SetDefaultPadding(root);
            DrawElements(root);
            return root;
        }

        private void DrawElements(VisualElement parent)
        {
            var titleEl = uitk.CreateTitle(
                scriptableObject.Localize(FcuLocKey.label_effects_tab),
                scriptableObject.Localize(FcuLocKey.tooltip_effects_tab));
            titleEl.AddSectionResetMenu(() =>
            {
                monoBeh.Settings.ShadowSettings.ShadowComponent = FcuDefaults.ShadowSettings.ShadowComponent;
                monoBeh.Settings.EffectSettings.BlurComponent = FcuDefaults.EffectSettings.BlurComponent;
                monoBeh.Settings.EffectSettings.VisualEffectComponent = FcuDefaults.EffectSettings.VisualEffectComponent;
                scriptableObject.RefreshTabs();
            });
            parent.Add(titleEl);
            parent.Add(uitk.Space10());

            var formContainer = uitk.CreateSectionPanel(withBorder: true);
            parent.Add(formContainer);

            var shadowComponentField = uitk.EnumField(scriptableObject.Localize(FcuLocKey.label_shadow_type), monoBeh.Settings.ShadowSettings.ShadowComponent);
            shadowComponentField.tooltip = scriptableObject.Localize(FcuLocKey.tooltip_shadow_type);

            void ApplyShadowComponentSelection(ShadowComponent requestedValue, bool updateField, bool logErrors)
            {
                var validatedValue = requestedValue;

#if LETAI_TRUESHADOW == false
                if (requestedValue == ShadowComponent.TrueShadow)
                {
                    if (logErrors)
                    {
                        Debug.LogError(scriptableObject.Localize(FcuLocKey.log_asset_not_imported, nameof(ShadowComponent.TrueShadow)));
                    }

                    validatedValue = ShadowComponent.Baked;
                }
#endif
#if UIFX_EXISTS == false
                if (requestedValue == ShadowComponent.UIFX)
                {
                    if (logErrors)
                    {
                        Debug.LogError(scriptableObject.Localize(FcuLocKey.log_asset_not_imported, nameof(ShadowComponent.UIFX)));
                    }

                    validatedValue = ShadowComponent.Baked;
                }
#endif

                if (updateField && (ShadowComponent)shadowComponentField.value != validatedValue)
                {
                    shadowComponentField.SetValueWithoutNotify(validatedValue);
                }

                monoBeh.Settings.ShadowSettings.ShadowComponent = validatedValue;
            }

            shadowComponentField.RegisterValueChangedCallback(evt =>
            {
                ApplyShadowComponentSelection((ShadowComponent)evt.newValue, updateField: true, logErrors: true);
            });
            shadowComponentField.AddResetMenu(monoBeh.Settings.ShadowSettings, FcuDefaults.ShadowSettings, s => s.ShadowComponent, (s, v) => s.ShadowComponent = v);
            formContainer.Add(shadowComponentField);
            ApplyShadowComponentSelection(monoBeh.Settings.ShadowSettings.ShadowComponent, updateField: true, logErrors: false);

            formContainer.Add(uitk.ItemSeparator());

            var blurComponentField = uitk.EnumField(scriptableObject.Localize(FcuLocKey.label_blur_type), monoBeh.Settings.EffectSettings.BlurComponent);
            blurComponentField.tooltip = scriptableObject.Localize(FcuLocKey.tooltip_blur_type);

            void ApplyBlurComponentSelection(BlurComponent requestedValue, bool updateField, bool logErrors)
            {
                var validatedValue = requestedValue;

#if UIFX_EXISTS == false
                if (requestedValue == BlurComponent.UIFX)
                {
                    if (logErrors)
                    {
                        Debug.LogError(scriptableObject.Localize(FcuLocKey.log_asset_not_imported, nameof(BlurComponent.UIFX)));
                    }

                    validatedValue = BlurComponent.Baked;
                }
#endif

                if (updateField && (BlurComponent)blurComponentField.value != validatedValue)
                {
                    blurComponentField.SetValueWithoutNotify(validatedValue);
                }

                monoBeh.Settings.EffectSettings.BlurComponent = validatedValue;
            }

            blurComponentField.RegisterValueChangedCallback(evt =>
            {
                ApplyBlurComponentSelection((BlurComponent)evt.newValue, updateField: true, logErrors: true);
            });
            blurComponentField.AddResetMenu(monoBeh.Settings.EffectSettings, FcuDefaults.EffectSettings, s => s.BlurComponent, (s, v) => s.BlurComponent = v);
            formContainer.Add(blurComponentField);
            ApplyBlurComponentSelection(monoBeh.Settings.EffectSettings.BlurComponent, updateField: true, logErrors: false);

            formContainer.Add(uitk.ItemSeparator());

            var visualEffectComponentField = uitk.EnumField(scriptableObject.Localize(FcuLocKey.label_visual_effect_type), monoBeh.Settings.EffectSettings.VisualEffectComponent);
            visualEffectComponentField.tooltip = scriptableObject.Localize(FcuLocKey.tooltip_visual_effect_type);

            void ApplyVisualEffectComponentSelection(VisualEffectComponent requestedValue, bool updateField, bool logErrors)
            {
                var validatedValue = requestedValue;

#if UIFX_EXISTS == false
                if (requestedValue == VisualEffectComponent.UIFX)
                {
                    if (logErrors)
                    {
                        Debug.LogError(scriptableObject.Localize(FcuLocKey.log_asset_not_imported, nameof(VisualEffectComponent.UIFX)));
                    }

                    validatedValue = VisualEffectComponent.Default;
                }
#endif

                if (updateField && (VisualEffectComponent)visualEffectComponentField.value != validatedValue)
                {
                    visualEffectComponentField.SetValueWithoutNotify(validatedValue);
                }

                monoBeh.Settings.EffectSettings.VisualEffectComponent = validatedValue;
            }

            visualEffectComponentField.RegisterValueChangedCallback(evt =>
            {
                ApplyVisualEffectComponentSelection((VisualEffectComponent)evt.newValue, updateField: true, logErrors: true);
            });
            visualEffectComponentField.AddResetMenu(monoBeh.Settings.EffectSettings, FcuDefaults.EffectSettings, s => s.VisualEffectComponent, (s, v) => s.VisualEffectComponent = v);
            formContainer.Add(visualEffectComponentField);
            ApplyVisualEffectComponentSelection(monoBeh.Settings.EffectSettings.VisualEffectComponent, updateField: true, logErrors: false);
        }
    }
}
