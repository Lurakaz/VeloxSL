// The same things of the game, under the names they have in 15.0 and in 14.2.9.
#if V14
global using BaseLocker = MapGeneration.Distributors.Locker;
global using BreakableGlass = BreakableWindow;
global using DecontaminationStatus = LightContainmentZoneDecontamination.DecontaminationController.DecontaminationStatus;
global using EntityId = System.Int32;
global using GeneratorBase = MapGeneration.Distributors.Scp079Generator;
global using ItemIdentifier = InventorySystem.Items.ItemIdentifier;
global using NewerAttribute = VeloxSL.Bridge.OptionalAttribute;
global using PrimitiveToyType = UnityEngine.PrimitiveType;
#else
global using BaseLocker = MapGeneration.Distributors.BaseLocker;
global using BreakableGlass = MapGeneration.Spawnables.BreakableGlass;
global using EntityId = UnityEngine.EntityId;
global using GeneratorBase = MapGeneration.Distributors.GeneratorBase;
global using ItemIdentifier = InventorySystem.Items.Identifiers.ItemIdentifier;
global using ItemSerialGenerator = InventorySystem.Items.Identifiers.ItemSerialGenerator;
global using ItemType = InventorySystem.Items.ItemType;
global using PrimitiveToyType = AdminToys.PrimitiveToyType;
#endif
