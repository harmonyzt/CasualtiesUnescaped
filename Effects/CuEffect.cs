// Every CU effect derives straight from the game's effect class. IL2CPP type injection
// does not need an extra abstract class in between, and the lifetime ("until the vitals
// tier changes") comes from the EffectOptions built in CuEffectCatalog.

global using CuEffect = EFT.HealthSystem.ActiveHealthController.Effect;
