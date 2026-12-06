using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace AutoAssignInventoryCaravan
{
	public static class CaravanDistributeItems
	{
#if DEBUG
		public static void DebugLog(string s)
		{
			Log.Message(s);
		}
#endif

		public static void DistributeThingsForPoliciesAndCarry(IEnumerable<Pawn> caravanPawns, List<ThingOwner> caravanInventories)
		{
			// get all required thingDefs from drug policies and carry assignments for all colonist pawns in the caravan
			var reqTotalAll = new Dictionary<ThingDef, int>();
			var reqCountPawns = new Dictionary<ThingDef, Dictionary<Pawn, int>>();
			foreach (var pawn in caravanPawns)
			{
				// only check colonists for required stuff
				if (pawn.IsColonist)
				{
					// create list of all thingDefs and their count required for this pawn via their drug policy and carry assignment
					foreach (var req in pawn.GetAllRequired())
					{
						var thingDef = req.Key;
						var count = req.Value;

						// remember the count of thingDef required in total and for this pawn
						if (reqTotalAll.TryAdd(thingDef, count))
							reqCountPawns.Add(thingDef, new Dictionary<Pawn, int> { { pawn, count } });
						else
						{
							reqTotalAll[thingDef] += count;
							reqCountPawns[thingDef].Add(pawn, count);
						}
					}
				}
			}

			// check special caravan inventories for required thingDefs
			if (caravanInventories != null)
			{
				foreach (var (thingDef, reqCountPawn) in reqCountPawns)
				{
					foreach (var (reqPawn, required) in reqCountPawn)
					{
						// get amount in inventory
						var inInventory = 0;
						foreach (var thing in reqPawn.inventory.innerContainer)
						{
							if (thing.def == thingDef)
								inInventory += thing.stackCount;
						}

						// calculated required amount
						var remainder = required - inInventory;
#if DEBUG
						DebugLog($"{thingDef} - {reqPawn}: inv {inInventory} req {required} rem {remainder}");
#endif
						if (remainder > 0)
						{
							// check if caravan inventories have anything
							foreach (var inventory in caravanInventories)
							{
								// all things in inventory
								foreach (var thing in inventory.Where(t => t.def == thingDef))
								{
									var (transferCount, _) = TransferThing(thing.holdingOwner, thing, reqPawn.inventory.innerContainer, remainder);
#if DEBUG
									DebugLog($"{thingDef} - {reqPawn}: {inventory.owner} has {thing.stackCount}, rem {remainder} -> {transferCount} transferred");
#endif
									remainder -= transferCount;
									if (remainder <= 0)
										break;
								}
							}
						}
					}
				}
			}

			// get all things and their counts for the required thingDefs in the inventories of all pawns in the caravan
			var invTotalAll = new Dictionary<ThingDef, int>();
			var invCountPawns = new Dictionary<ThingDef, Dictionary<Pawn, int>>();
			var inventoriesAll = new Dictionary<ThingDef, Dictionary<Pawn, List<Thing>>>();
			// create dictionaries for required thingDefs
			foreach (var thingDef in reqTotalAll.Keys)
			{
				invTotalAll.Add(thingDef, 0);
				invCountPawns.Add(thingDef, []);
				inventoriesAll.Add(thingDef, []);
			}
			// check each pawn's inventory for required things
			foreach (var pawn in caravanPawns)
			{
				foreach (var thing in pawn.inventory.innerContainer)
				{
					var thingDef = thing.def;

					// sort out only things that are required
					if (invTotalAll.ContainsKey(thingDef))
					{
						var count = thing.stackCount;

						// remember the total of required thingDef found in all inventories
						invTotalAll[thingDef] += count;

						// remember the count of required thingDef found in this pawn's inventory
						var invCountForPawn = invCountPawns[thingDef];
						var inventoryForPawn = inventoriesAll[thingDef];
						if (invCountForPawn.TryAdd(pawn, count))
							inventoryForPawn.Add(pawn, [thing]);
						else
						{
							invCountForPawn[pawn] += count;
							inventoriesAll[thingDef][pawn].Add(thing);
						}
					}
				}
			}

			// iterate over all required thingDefs
			foreach (var thingDef in reqTotalAll.Keys)
			{
#if DEBUG
				DebugLog($"--- Thing: {thingDef}");

				// debug output: required
				DebugLog($"- req total: {reqTotalAll[thingDef]}");
				foreach (var pair in reqCountPawns[thingDef])
					DebugLog($"{pair.Value} -> {pair.Key}");

				// debug output: inventory
				if (invTotalAll.TryGetValue(thingDef, out int invTotalThing))
				{
					DebugLog($"- inv total: {invTotalThing}");
					foreach (var pair in invCountPawns[thingDef])
						DebugLog($"{pair.Value} -> {pair.Key}");
				}
#endif

				// check if any pawn has thingDef things in their inventory
				var invTotal = invTotalAll[thingDef];
				if (invTotal == 0)
				{
#if DEBUG
					DebugLog($"None of {thingDef} found in inventories; continuing");
#endif
					continue;
				}

				// get required and inventory count pawn lists for thingDef
				var reqCountPawn = reqCountPawns[thingDef];
				var invCountPawn = invCountPawns[thingDef];

				// if more is required than available in inventories, distribute the available amount in relation to the required amount per pawn
				var reqTotal = reqTotalAll[thingDef];
				if (reqTotal > invTotal)
				{
					var reqCountPawnOri = new Dictionary<Pawn, int>(reqCountPawn);
					var pawns = reqCountPawn.Keys.ToList();
					var ratio = invTotal / (float)reqTotal;
					var remainder = invTotal;
					foreach (var pawn in pawns)
					{
						var amount = (int)(reqCountPawn[pawn] * ratio);
						reqCountPawn[pawn] = amount;
						remainder -= amount;
					}
					var total = 0;
					foreach (var pawn in pawns)
					{
						if (remainder > 0 && reqCountPawn[pawn] < reqCountPawnOri[pawn])
						{
							reqCountPawn[pawn]++;
							remainder--;
						}
						if (reqCountPawn[pawn] == 0)
							reqCountPawn.Remove(pawn);
						else
							total += reqCountPawn[pawn];
					}
					if (total != invTotal)
						Log.Warning($"{nameof(AutoAssignInventoryCaravan)}: Total ({total}) was not equal invTotal ({invTotal}) for {thingDef}; remainder is {remainder}, {reqTotal} was required, ratio is {ratio}");

#if DEBUG
					DebugLog($"- limiting (reqTotal > invTotal)");
					foreach (var pair in reqCountPawns[thingDef])
						DebugLog($"{pair.Value} -> {pair.Key}");
#endif
				}

				Distribute(thingDef, reqCountPawn, invCountPawn, inventoriesAll[thingDef]);
			}
		}

		private static void Distribute(
			ThingDef thingDef, 
			Dictionary<Pawn, int> reqThingDef,
			Dictionary<Pawn, int> invThingDef,
			Dictionary<Pawn, List<Thing>> inventories)
		{
			// check for required thingDefs already being in the correct inventory
			foreach (var pawn in reqThingDef.Keys.ToList())
			{
				// pawn requires thingDef and has it in inventory
				if (invThingDef.TryGetValue(pawn, out int inv))
				{
					var req = reqThingDef[pawn];
					// has more in inventory than required
					if (inv > req)
					{
						// remove pawn from required-list and reduce inventory count for pawn
						reqThingDef.Remove(pawn);
						invThingDef[pawn] -= req;
					}
					// has exactly the amount required in inventory
					else if (inv == req)
					{
						// remove pawn from required- and inventory-list
						reqThingDef.Remove(pawn);
						invThingDef.Remove(pawn);
					}
					// has less in inventory than required
					else
					{
						// reduce required count and remove from inventory-list
						reqThingDef[pawn] -= inv;
						invThingDef.Remove(pawn);
					}
				}
			}

#if DEBUG
			DebugLog($"--- Looking for {thingDef}");
#endif

			// get pawns requiring thingDef and pawns with thingDef in their inventory as lists as to not cause problems when removing entries while iterating
			var reqPawns = reqThingDef.Keys.ToList();
			var invPawns = invThingDef.Keys.OrderBy((p) => p.IsColonist).ToList();

			// iterate over pawns requiring thingDef
			for (int i = 0; i < reqPawns.Count;)
			{
				var reqPawn = reqPawns[i];
				var req = reqThingDef[reqPawn];
#if DEBUG
				DebugLog($"req {req} {reqPawn}");
#endif

				// iterate over pawns with thingDef in their inventory
				for (int j = 0; j < invPawns.Count;)
				{
					var invPawn = invPawns[j];

					// at this point a pawn can only be in one of the two lists, not in both, as we already sorted the other cases out at the start of the method
					if (reqPawn == invPawn)
					{
						Log.Error($"Error trying to distribute item {thingDef.defName} between pawns; reqPawn ({reqPawn}) == invPawn ({invPawn})!");
						continue;
					}

					var inv = invThingDef[invPawn];
#if DEBUG
					DebugLog($"inv {inv} {invPawn}");
#endif

					int count;
					// invPawn has more thingDef in inventory than reqPawn requires
					if (inv > req)
					{
						// remove reqPawn from required-list and decrease amount of thingDef in invPawn inventory
						reqPawns.Remove(reqPawn);
						invThingDef[invPawn] -= req;
						count = req;
						j++;
					}
					// invPawn has exactly the amount of thingDef in inventory as reqPawn requires
					else if (inv == req)
					{
						// remove both pawns from their respective lists
						reqPawns.Remove(reqPawn);
						invPawns.Remove(invPawn);
						count = req;
					}
					// invPawn has fewer thingDef in inventory than reqPawn requires
					else
					{
						// remove invPawn from inventory-list and decrease amount of thingDef required for reqPawn 
						reqThingDef[reqPawn] -= inv;
						invPawns.Remove(invPawn);
						count = inv;
					}

					// decrease required and inventory counts
#if DEBUG
					DebugLog($"inv {invPawn} ({inv}) >> {count} >> req {reqPawn} ({req})");
#endif
					req -= count;
					inv -= count;

					// transfer the required things from invPawn's inventory to reqPawn
					TransferRequired(thingDef, count, reqPawn, invPawn, inventories[invPawn]);

					// stop searching through inventories when all thingDef-requirements for this pawn are met
					if (req == 0)
						break;
				}

				// make sure all required items have been distributed
				if (req != 0)
					Log.Error($"Error trying to distribute item {thingDef.defName} between pawns; {nameof(req)} != 0: {req} for {reqPawn}");
			}
		}

		private static void TransferRequired(ThingDef thingDef, int count, Pawn reqPawn, Pawn invPawn, List<Thing> thingsOnInvPawn)
		{
			var remainder = count;
			// iterate backwards to properly handle removed things
			for (int i = thingsOnInvPawn.Count - 1; i >= 0; i--)
			{
				var thing = thingsOnInvPawn[i];
				if (thing.def == thingDef)
				{
					// try to transfer things
					var (transferCount, allTransferred) = TransferThing(thing.holdingOwner, thing, reqPawn.inventory.innerContainer, remainder);
#if DEBUG
					DebugLog($"Transferred {transferCount} / {thing.stackCount} of {thing} ({thingDef}) from {invPawn} to {reqPawn} (rem {remainder})");
#endif

					// all of it has been transferred, remove thing
					if (allTransferred)
						thingsOnInvPawn.Remove(thing);

					// subtract transfered count from remainder
					remainder -= transferCount;
					if (remainder == 0)
						break;
				}
			}
			if (remainder > 0)
				Log.Error($"{nameof(TransferRequired)} could not find enough items to transfer for {thingDef} on {invPawn}; {remainder} out of {count} left");
		}

		private static Dictionary<ThingDef, int> GetAllRequired(this Pawn pawn)
		{
			var result = new Dictionary<ThingDef, int>();
			// Drug policy "Keep in inventory"-assignments
			foreach (var entry in pawn.drugs.CurrentPolicy.entriesInt)
			{
				var thingDef = entry.drug;
				var count = entry.takeToInventory;
				if (count > 0)
				{
					if (!result.TryAdd(thingDef, count))
						result[thingDef] += count;
				}
			}
			// Assign-tab Carry-assignments
			foreach (var carry in pawn.inventoryStock.stockEntries)
			{
				var thingDef = carry.Value.thingDef;
				var count = carry.Value.count;
				if (count > 0)
				{
					if (!result.TryAdd(thingDef, count))
						result[thingDef] += count;
				}
			}
			return result;
		}

		private static (int, bool) TransferThing(ThingOwner thingOwner, Thing thing, ThingOwner otherContainer, int transferCount)
		{
			var previousStackCount = thing.stackCount;
			thingOwner.TryTransferToContainer(thing, otherContainer, transferCount, out Thing resultThing);
#if DEBUG
			DebugLog($"TransferThing {transferCount} / {previousStackCount} " +
				$"'{thing}' ({thing.stackCount}) held by '{((Pawn_InventoryTracker)thing.holdingOwner?.owner)?.pawn}'" +
				$">> '{resultThing}' ({resultThing?.stackCount}) held by '{((Pawn_InventoryTracker)resultThing?.holdingOwner?.owner)?.pawn}'");
#endif

			// entire thing transferred
			if (otherContainer.Contains(thing))
				return (previousStackCount, true);

			// partially transferred
			return (previousStackCount - thing.stackCount, false);
		}
	}
}
