#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using DA_Assets.UCC.Model;
using NUnit.Framework;
using UnityEngine;

namespace DA_Assets.UCC.Tests.Editor
{
    public sealed class UIFXEffectSettingsTests
    {
        [Test]
        public void SettingsModel_MatchesApprovedUIFXPlan()
        {
            Type effectSettingsType = typeof(SettingsLinker).Assembly.GetType("DA_Assets.UCC.Model.EffectSettings");
            var effectSettings = new EffectSettings();

            Assert.That(effectSettingsType, Is.Not.Null);
            Assert.That(effectSettingsType.GetProperty("BlurComponent"), Is.Not.Null);
            Assert.That(effectSettingsType.GetProperty("VisualEffectComponent"), Is.Not.Null);
            Assert.That(typeof(SettingsLinker).GetField("EffectSettings"), Is.Not.Null);
            Assert.That(typeof(ShadowSettings).GetProperty("BlurComponent"), Is.Null);
            Assert.That(typeof(ShadowSettings).GetProperty("VisualEffectComponent"), Is.Null);
            Assert.That((int)ShadowComponent.UIFX, Is.EqualTo(2));
            Assert.That((int)BlurComponent.UIFX, Is.EqualTo(1));
            Assert.That((int)VisualEffectComponent.Default, Is.EqualTo(0));
            Assert.That((int)VisualEffectComponent.UIFX, Is.EqualTo(1));
            Assert.That(Enum.GetNames(typeof(VisualEffectComponent)), Does.Contain("Default"));
            Assert.That(Enum.GetNames(typeof(VisualEffectComponent)), Does.Not.Contain("Baked"));
            Assert.That(effectSettings.BlurComponent, Is.EqualTo(BlurComponent.Baked));
            Assert.That(effectSettings.VisualEffectComponent, Is.EqualTo(VisualEffectComponent.Default));
        }

        [Test]
        public void SettingsWindow_UsesSingleEffectsTabForShadowsAndEffects()
        {
            Type effectsTabType = Type.GetType("DA_Assets.UCC.EffectsTab, DA_Assets.UCC.Editor");
            Type shadowsTabType = Type.GetType("DA_Assets.UCC.ShadowsTab, DA_Assets.UCC.Editor");
            PropertyInfo effectsTabProperty = typeof(FcuSettingsWindow).GetProperty(
                "EffectsTab",
                BindingFlags.Instance | BindingFlags.NonPublic);
            PropertyInfo shadowsTabProperty = typeof(FcuSettingsWindow).GetProperty(
                "ShadowsTab",
                BindingFlags.Instance | BindingFlags.NonPublic);
            string effectsTabSource = File.ReadAllText(Path.Combine(
                Application.dataPath,
                "DA-Assets",
                "UI-Converter-Core",
                "Editor",
                "Scripts",
                "Tabs",
                "EffectsTab.cs"));
            string settingsWindowSource = File.ReadAllText(Path.Combine(
                Application.dataPath,
                "DA-Assets",
                "UI-Converter-Core",
                "Editor",
                "Scripts",
                "Windows",
                "FcuSettingsWindow.cs"));

            Assert.That(effectsTabType, Is.Not.Null);
            Assert.That(effectsTabProperty, Is.Not.Null);
            Assert.That(shadowsTabType, Is.Null);
            Assert.That(shadowsTabProperty, Is.Null);
            Assert.That(effectsTabSource, Does.Contain("Settings.ShadowSettings.ShadowComponent"));
            Assert.That(effectsTabSource, Does.Contain("uitk.CreateTitle"));
            Assert.That(effectsTabSource, Does.Contain("uitk.CreateSectionPanel(withBorder: true)"));
            Assert.That(effectsTabSource, Does.Contain("uitk.ItemSeparator"));
            Assert.That(settingsWindowSource, Does.Not.Contain("ShadowsTab"));
            Assert.That(Enum.GetNames(typeof(FcuLocKey)), Does.Contain("label_effects_tab"));
            Assert.That(Enum.GetNames(typeof(FcuLocKey)), Does.Contain("tooltip_effects_tab"));
            Assert.That(Enum.GetNames(typeof(FcuLocKey)), Does.Not.Contain("label_shadows_tab"));
            Assert.That(Enum.GetNames(typeof(FcuLocKey)), Does.Not.Contain("tooltip_shadows_tab"));
        }
    }
}
#endif
