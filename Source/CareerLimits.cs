using System;
using System.Collections.Generic;

namespace ProceduralShapes
{
    // How large parts may be with the technology researched so far, from the PROCEDURALSHAPES_LIMIT
    // nodes in Stock.cfg. Only in stock career and science games: RP-1 has its own tooling costs.
    public static class CareerLimits
    {
        public static double Diameter { get; private set; } = double.MaxValue;
        public static double Length { get; private set; } = double.MaxValue;
        static string nextTitle = "";

        static bool Progression => HighLogic.CurrentGame != null
            && (HighLogic.CurrentGame.Mode == Game.Modes.CAREER || HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX);

        public static bool Researched(string tech) => string.IsNullOrEmpty(tech) || !Progression
            || ResearchAndDevelopment.GetTechnologyState(tech) == RDTech.State.Available;

        // Called when the editor starts; nothing can be researched while it is open.
        public static void Refresh()
        {
            Diameter = Length = double.MaxValue;
            nextTitle = "";
            if (!Progression || !Settings.CareerLimits) return;
            ConfigNode[] limits = GameDatabase.Instance.GetConfigNodes("PROCEDURALSHAPES_LIMIT");
            if (limits.Length == 0) return;
            double diameter = 0, length = 0;
            foreach (ConfigNode n in limits)
            {
                if (!Researched(n.GetValue("tech"))) continue;
                diameter = Math.Max(diameter, FuelType.Number(n, "diameter", 0));
                length = Math.Max(length, FuelType.Number(n, "length", 0));
            }
            if (diameter <= 0 || length <= 0) return;
            Diameter = diameter;
            Length = length;
            // The smallest step up that is still to be researched.
            double best = double.MaxValue;
            foreach (ConfigNode n in limits)
            {
                double d = FuelType.Number(n, "diameter", 0);
                if (Researched(n.GetValue("tech")) || d <= diameter || d >= best) continue;
                best = d;
                nextTitle = n.GetValue("title") ?? "";
            }
        }

        public static string Message(string what, double limit) =>
            what + " limit for now: " + limit.ToString("0.##") + " m"
            + (nextTitle.Length > 0 ? ". Research " + nextTitle + " for more" : "");
    }
}
