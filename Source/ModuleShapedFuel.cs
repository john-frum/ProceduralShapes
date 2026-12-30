using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ProceduralShapes
{
    // One choice of contents for a tank, read from a PROCEDURALSHAPES_FUEL node in Stock.cfg.
    public class FuelType
    {
        public string Name, Title, Tech;
        public float DryDensity, DryCost;        // t and funds per m3
        public readonly List<KeyValuePair<string, double>> Resources = new List<KeyValuePair<string, double>>();   // units per m3

        static List<FuelType> all;
        public static void Forget() => all = null;

        public static List<FuelType> All
        {
            get
            {
                if (all != null) return all;
                all = new List<FuelType>();
                foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("PROCEDURALSHAPES_FUEL"))
                {
                    var f = new FuelType { Name = n.GetValue("name"), Tech = n.GetValue("tech") ?? "" };
                    if (string.IsNullOrEmpty(f.Name)) continue;
                    f.Title = n.GetValue("title") ?? f.Name;
                    f.DryDensity = (float)Number(n, "dryDensity", 0);
                    f.DryCost = (float)Number(n, "dryCost", 0);
                    foreach (ConfigNode r in n.GetNodes("RESOURCE"))
                    {
                        string resource = r.GetValue("name");
                        // Skip resources this game does not have.
                        if (resource != null && PartResourceLibrary.Instance.GetDefinition(resource) != null)
                            f.Resources.Add(new KeyValuePair<string, double>(resource, Number(r, "unitsPerM3", 0)));
                    }
                    all.Add(f);
                }
                return all;
            }
        }

        public static double Number(ConfigNode n, string key, double fallback)
        {
            double x;
            return double.TryParse(n.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : fallback;
        }
    }

    // Fuel, dry mass and cost of a shaped tank in a game without RealFuels. Added by Stock.cfg.
    public class ModuleShapedFuel : PartModule
    {
        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "Contents"), UI_ChooseOption(scene = UI_Scene.Editor)]
        public string fuelType = "";
        [KSPField] public float massMultiplier = 1;       // of the empty tank
        [KSPField] public float costMultiplier = 1;
        [KSPField] public float dryMassPerM2 = 0.003f;    // the lightest any skin gets, for small and hollow parts

        double volume;

        public FuelType Fuel
        {
            get
            {
                List<FuelType> all = FuelType.All;
                return all.Find(f => f.Name == fuelType) ?? (all.Count > 0 ? all[0] : null);
            }
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (!HighLogic.LoadedSceneIsEditor || Fuel == null) return;
            fuelType = Fuel.Name;
            var options = Fields["fuelType"].uiControlEditor as UI_ChooseOption;
            if (options == null) return;
            var names = new List<string>();
            var titles = new List<string>();
            foreach (FuelType f in FuelType.All)
            {
                // What the craft already carries stays on the list, whatever the tech.
                if (f.Name != fuelType && !CareerLimits.Researched(f.Tech)) continue;
                names.Add(f.Name);
                titles.Add(f.Title);
            }
            options.options = names.ToArray();
            options.display = titles.ToArray();
            options.onFieldChanged = OnFuelChanged;
        }

        void OnFuelChanged(BaseField field, object before)
        {
            SetVolume(volume);
            foreach (Part p in part.symmetryCounterparts)
            {
                var other = p.FindModuleImplementing<ModuleShapedFuel>();
                if (other == null) continue;
                other.fuelType = fuelType;
                other.SetVolume(other.volume);
            }
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        // Editor only: in flight the saved resources stay as they are.
        public void SetVolume(double newVolume)
        {
            volume = newVolume;
            FuelType fuel = Fuel;
            if (!HighLogic.LoadedSceneIsEditor || fuel == null) return;
            bool listChanged = false;

            // Drop what other fuel types put in. Resources from other mods are not ours to touch.
            foreach (FuelType f in FuelType.All)
                foreach (var r in f.Resources)
                {
                    if (fuel.Resources.Exists(wanted => wanted.Key == r.Key)) continue;
                    PartResource old = part.Resources[r.Key];
                    if (old == null) continue;
                    part.Resources.Remove(old);
                    listChanged = true;
                }

            foreach (var r in fuel.Resources)
            {
                double max = Math.Round(volume * r.Value, 2);
                PartResource resource = part.Resources[r.Key];
                if (resource == null)
                {
                    var node = new ConfigNode("RESOURCE");
                    node.AddValue("name", r.Key);
                    node.AddValue("amount", max.ToString(CultureInfo.InvariantCulture));
                    node.AddValue("maxAmount", max.ToString(CultureInfo.InvariantCulture));
                    part.AddResource(node);
                    listChanged = true;
                    continue;
                }
                // Keep the tank as full as it was.
                double share = resource.maxAmount > 0 ? resource.amount / resource.maxAmount : 1;
                resource.maxAmount = max;
                resource.amount = max * Math.Min(1, share);
            }
            part.ResetSimulationResources();
            if (!listChanged) return;
            GameEvents.onPartResourceListChange.Fire(part);
            MonoUtilities.RefreshPartContextWindow(part);
        }

        public float DryMass(double tankVolume, double area)
        {
            FuelType fuel = Fuel;
            double byVolume = fuel == null ? 0 : tankVolume * fuel.DryDensity * massMultiplier;
            return (float)Math.Max(byVolume, area * dryMassPerM2);
        }

        // KSP takes the price of a full tank and subtracts what is missing.
        public float Cost(double tankVolume)
        {
            FuelType fuel = Fuel;
            if (fuel == null) return 0;
            double cost = tankVolume * fuel.DryCost * costMultiplier;
            foreach (var r in fuel.Resources)
                cost += tankVolume * r.Value * PartResourceLibrary.Instance.GetDefinition(r.Key).unitCost;
            return (float)cost;
        }

        public override string GetInfo()
        {
            var titles = new List<string>();
            foreach (FuelType f in FuelType.All) titles.Add(f.Title);
            return "Choose the contents in the part's right-click menu:\n" + string.Join("\n", titles.ToArray());
        }

        public override string GetModuleDisplayName() => "Contents";
    }
}
