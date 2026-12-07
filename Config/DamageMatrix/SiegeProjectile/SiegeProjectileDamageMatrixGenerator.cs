// Config/DamageMatrix/SiegeProjectile/SiegeProjectileDamageMatrixGenerator.cs
//
// PURPOSE: Writes CrusaderDETweaker_SiegeProjectileDamage.csv with the game's values when it does not exist.
//          Rows = target units, columns = Mangonel, Catapult, Trebuchet.
//
using System;
using System.Linq;
using CrusaderDETweaker.Config.DamageMatrix.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile
{
    internal class SiegeProjectileDamageMatrixGenerator : MatrixGenerator<SiegeProjectileType, eChimps>
    {
        protected override string FilePath => MatrixPaths.SiegeProjectileDamage;

        protected override SiegeProjectileType[] GetAttackers() =>
            (SiegeProjectileType[])Enum.GetValues(typeof(SiegeProjectileType));

        protected override eChimps[] GetDefenders() =>
            UnitMatrixHelper.GetModifiableUnits().Where(SiegeProjectilePatch.Supports).ToArray();

        protected override int GetDamageValue(SiegeProjectileType projectile, eChimps defender) =>
            SiegeProjectilePatch.GameValue(projectile, defender);
    }
}
