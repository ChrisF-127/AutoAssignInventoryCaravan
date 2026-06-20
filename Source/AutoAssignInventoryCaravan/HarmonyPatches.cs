using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace AutoAssignInventoryCaravan
{
	[StaticConstructorOnStartup]
	public static class HarmonyPatches
	{
		static HarmonyPatches()
		{
			Harmony harmony = new Harmony("syrus.autoassigninventorycaravan");

			harmony.Patch(
				AccessTools.Method(typeof(CaravanEnterMapUtility), nameof(CaravanEnterMapUtility.Enter), 
					new Type[] { typeof(Caravan), typeof(Map), typeof(Func<Pawn, IntVec3>), typeof(CaravanDropInventoryMode), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(CaravanEnterMapUtility_Enter_Prefix)),
				postfix: new HarmonyMethod(typeof(HarmonyPatches), nameof(CaravanEnterMapUtility_Enter_Postfix)));

			harmony.Patch(
				AccessTools.Method(typeof(TransportersArrivalAction_LandInSpecificCell), nameof(TransportersArrivalAction_LandInSpecificCell.Arrived)),
				prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(TransportersArrivalAction_LandInSpecificCell_Arrived_Prefix)));
		}


		public static void CaravanEnterMapUtility_Enter_Prefix(Caravan caravan, out List<Pawn> __state)
		{
			__state = new List<Pawn>();

			if (caravan != null)
			{
				// save a list of all pawns that were in the caravan
				foreach (var pawn in caravan.pawns)
					__state.Add(pawn);
			}
		}
		public static void CaravanEnterMapUtility_Enter_Postfix(List<Pawn> __state)
		{
			if (!(__state?.Count > 0))
				return;

			// distribute items
			CaravanDistributeItems.DistributeThingsForPoliciesAndCarry(__state, null);
		}


		public static void TransportersArrivalAction_LandInSpecificCell_Arrived_Prefix(List<ActiveTransporterInfo> transporters)
		{
			if (!(transporters?.Count > 0))
				return;

			// get all pawns and transporter inventories
			var caravanPawns = new List<Pawn>();
			var caravanInventories = new List<ThingOwner>();
			foreach (var transporter in transporters)
			{
				var innerContainer = transporter.innerContainer;
				if (!(innerContainer?.Count > 0))
					continue;

				caravanPawns.AddRange(innerContainer.OfType<Pawn>());
				caravanInventories.Add(innerContainer);
			}

			if (caravanPawns.Count == 0)
				return;

			// distribute items
			CaravanDistributeItems.DistributeThingsForPoliciesAndCarry(caravanPawns, caravanInventories);
		}
	}
}
