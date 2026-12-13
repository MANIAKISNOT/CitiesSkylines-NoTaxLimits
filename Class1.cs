using System;
using System.Reflection;
using ColossalFramework.UI;
using ICities;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NoTaxLimits
{
    public class ModInfo : IUserMod
    {
        public string Name => "No Tax Limits (Up to 50%)";
        public string Description => "Налоги до 50% без жалоб TaxesTooHigh.";

        public void OnEnabled()
        {
            TaxSimulationPatcher.TryPatch();
            Debug.Log("[NoTaxLimits] Мод включён.");
        }

        public void OnDisabled()
        {
            Debug.Log("[NoTaxLimits] Мод выключен.");
        }
    }

    public sealed class ModLoadingExtension : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            bool isPlayableMode =
                mode.Equals(LoadMode.NewGame) ||
                mode.Equals(LoadMode.NewGameFromScenario) ||
                mode.Equals(LoadMode.LoadGame);

            if (isPlayableMode)
            {
                TaxSimulationPatcher.TryPatch();
                TaxSliderExtender.ApplyMaxTaxLimit(50f);
            }
        }
    }

    public static class TaxSliderExtender
    {
        public static void ApplyMaxTaxLimit(float maxTax)
        {
            try
            {
                UISlider[] sliders = UnityEngine.Object.FindObjectsOfType<UISlider>();
                if (object.ReferenceEquals(sliders, null)) return;

                int updated = 0;
                for (int i = 0; i < sliders.Length; i++)
                {
                    UISlider slider = sliders[i];
                    if (object.ReferenceEquals(slider, null)) continue;

                    string sliderName = slider.name;
                    if (string.IsNullOrEmpty(sliderName))
                    {
                        sliderName = string.Empty;
                    }

                    bool isTaxSlider =
                        sliderName.IndexOf("Tax", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sliderName.IndexOf("Slider", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (isTaxSlider && slider.maxValue >= 25f && slider.maxValue <= 35f)
                    {
                        slider.maxValue = maxTax;
                        updated++;
                    }
                }

                Debug.Log("[NoTaxLimits] Обновлено слайдеров: " + updated);
            }
            catch (Exception ex)
            {
                Debug.LogError("[NoTaxLimits] Ошибка слайдеров: " + ex);
            }
        }
    }

    public static class TaxSimulationPatcher
    {
        private static bool _patched;

        public static void TryPatch()
        {
            if (_patched) return;

            try
            {
                Type harmonyType = null;
                Type harmonyMethodType = null;

                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    if (object.ReferenceEquals(asm, null)) continue;

                    string asmName = asm.GetName().Name;
                    bool isHarmony =
                        asmName.Equals("0Harmony") ||
                        asmName.Equals("CitiesHarmony.Harmony");

                    if (isHarmony)
                    {
                        if (object.ReferenceEquals(harmonyType, null))
                        {
                            harmonyType = asm.GetType("HarmonyLib.Harmony", false);
                        }
                        if (object.ReferenceEquals(harmonyMethodType, null))
                        {
                            harmonyMethodType = asm.GetType("HarmonyLib.HarmonyMethod", false);
                        }
                    }
                }

                if (object.ReferenceEquals(harmonyType, null) || object.ReferenceEquals(harmonyMethodType, null))
                {
                    Debug.LogWarning("[NoTaxLimits] Harmony не найден.");
                    return;
                }

                MethodInfo postfixMethod = typeof(TaxSimulationPatcher).GetMethod(
                    nameof(SimulationStepActivePostfix),
                    BindingFlags.Static | BindingFlags.Public);

                if (object.ReferenceEquals(postfixMethod, null))
                {
                    return;
                }

                object harmonyInstance = Activator.CreateInstance(
                    harmonyType,
                    new object[] { "leopold.local.citiesskylines.notaxlimits.simstep" });

                object postfixHarmonyMethod = Activator.CreateInstance(
                    harmonyMethodType,
                    new object[] { postfixMethod });

                MethodInfo patchMethod = null;
                MethodInfo[] hMethods = harmonyType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < hMethods.Length; i++)
                {
                    MethodInfo m = hMethods[i];
                    if (m.Name.Equals("Patch") && m.GetParameters().Length >= 3)
                    {
                        patchMethod = m;
                        break;
                    }
                }

                if (object.ReferenceEquals(patchMethod, null))
                {
                    return;
                }

                Type[] aiTypes = new Type[]
                {
                    typeof(ResidentialBuildingAI),
                    typeof(CommercialBuildingAI),
                    typeof(IndustrialBuildingAI),
                    typeof(IndustrialExtractorAI),
                    typeof(OfficeBuildingAI)
                };

                int patchedCount = 0;
                for (int t = 0; t < aiTypes.Length; t++)
                {
                    Type aiType = aiTypes[t];
                    if (object.ReferenceEquals(aiType, null)) continue;

                    MethodInfo target = aiType.GetMethod(
                        "SimulationStepActive",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

                    if (object.ReferenceEquals(target, null)) continue;

                    ParameterInfo[] parameters = patchMethod.GetParameters();
                    object[] args = new object[parameters.Length];
                    args[0] = target;
                    if (parameters.Length > 1) args[1] = null;
                    if (parameters.Length > 2) args[2] = postfixHarmonyMethod;
                    for (int p = 3; p < args.Length; p++)
                    {
                        args[p] = null;
                    }

                    patchMethod.Invoke(harmonyInstance, args);
                    patchedCount++;
                }

                _patched = patchedCount > 0;
                Debug.Log("[NoTaxLimits] Пропатчено SimulationStepActive: " + patchedCount);
            }
            catch (Exception ex)
            {
                Debug.LogError("[NoTaxLimits] Ошибка патча SimulationStepActive: " + ex);
            }
        }

        public static void SimulationStepActivePostfix(ref Building buildingData)
        {
            buildingData.m_taxProblemTimer = 0;
            buildingData.m_problems = Notification.RemoveProblems(
                buildingData.m_problems,
                Notification.Problem1.TaxesTooHigh);
        }
    }
}
