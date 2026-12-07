// Config/DamageMatrix/SiegeProjectile/SiegeProjectileDamageMatrixLoader.cs
//
// PURPOSE: Applies CrusaderDETweaker_SiegeProjectileDamage.csv through SiegeProjectilePatch. Values of 0 or more that
//          differ from the game's are applied; -1 and the game's own value leave the game's code in charge of that cell.
//
// IMPORTANT FOR AI AGENTS:
// - Only the desired table changes here; the game's code follows at the next UnitPatches.Commit (launch, engine-thread
//   map events). TemplateBaseline restores a cell to -1 (the game's chain).
//
using System;
using CrusaderDETweaker.Config.DamageMatrix.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile
{
    internal class SiegeProjectileDamageMatrixLoader : MatrixLoader<SiegeProjectileType, eChimps>
    {
        protected override string FilePath => MatrixPaths.SiegeProjectileDamage;

        protected override Nullable<SiegeProjectileType>[] ParseAttackerHeaders(string[] headers) =>
            ParseEnumHeaders<SiegeProjectileType>(headers);

        protected override Nullable<eChimps>[] ParseDefenderHeaders(string[] headers) =>
            ParseEnumHeaders<eChimps>(headers);

        protected override bool ApplyDamageValue(SiegeProjectileType projectile, eChimps defender, int damage)
        {
            SiegeProjectilePatch.Set(projectile, defender, damage);
            return true;
        }

        protected override string BaselineKey(SiegeProjectileType projectile, eChimps defender) =>
            $"siegeProjectile|{projectile}|{defender}";

        protected override Action CaptureRestore(SiegeProjectileType projectile, eChimps defender)
        {
            if (!SiegeProjectilePatch.Supports(defender)) return null;
            int original = SiegeProjectilePatch.Get(projectile, defender);
            return () => SiegeProjectilePatch.Set(projectile, defender, original);
        }

        protected override bool ShouldSkipDefender(eChimps defender) =>
            UnitMatrixHelper.ShouldSkipUnit(defender) || !SiegeProjectilePatch.Supports(defender);
    }
}
