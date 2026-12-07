// Config/DamageMatrix/Core/MatrixLoader.cs
using System;
using System.Collections.Generic;

namespace CrusaderDETweaker.Config.DamageMatrix.Core
{
    /// <summary>
    /// Base class for all matrix loaders using Template Method pattern.
    /// Defines the common workflow for loading and applying damage matrices.
    /// CSV Format: Rows = Defenders, Columns = Attackers
    /// </summary>
    /// <typeparam name="TAttacker">The attacker entity type (eChimps, projectile type, etc.)</typeparam>
    /// <typeparam name="TDefender">The defender entity type (eChimps)</typeparam>
    internal abstract class MatrixLoader<TAttacker, TDefender>
        where TAttacker : struct
        where TDefender : struct
    {
        /// <summary>
        /// The file path to load the matrix from.
        /// </summary>
        protected abstract string FilePath { get; }

        /// <summary>
        /// Template Method: Load the damage matrix and apply it to the game.
        /// Returns true if loading was successful.
        /// </summary>
        public bool Load()
        {
            if (!System.IO.File.Exists(FilePath))
            {
                Plugin.Logger.LogWarning($"Matrix file not found: {FilePath}");
                return false;
            }

            try
            {
                Plugin.Logger.LogInfo($"Loading damage matrix: {FilePath}");

                // Step 1: Read the CSV file (rows = defenders, columns = attackers)
                var (rowHeaders, columnHeaders, matrix) = CsvHelper.ReadMatrix(FilePath);

                // Step 2: Parse headers to entities
                var defenders = ParseDefenderHeaders(rowHeaders);
                var attackers = ParseAttackerHeaders(columnHeaders);

                // Step 3: Validate dimensions
                if (defenders.Length != matrix.GetLength(0) || attackers.Length != matrix.GetLength(1))
                {
                    Plugin.Logger.LogError("Matrix dimensions don't match parsed entities");
                    return false;
                }

                // Step 4: Apply each damage value to the game
                var (appliedCount, skippedCount) = MatrixApplicationLoop.ApplyMatrix(
                    attackers,
                    defenders,
                    matrix,
                    (attacker, defender, damage) =>
                        !attacker.HasValue || !defender.HasValue ||
                        ShouldSkipAttacker(attacker.Value) || ShouldSkipDefender(defender.Value) ||
                        !ValidateDamageValue(damage),
                    (attacker, defender, damage) =>
                    {
                        // Remember the game's own value the first time this cell is written
                        // (ConfigLoader.ReapplyTemplateConfigs restores it first; Config/Core/TemplateBaseline.cs).
                        string key = BaselineKey(attacker, defender);
                        if (key != null)
                            Config.Core.TemplateBaseline.BeforeWrite(key, () => CaptureRestore(attacker, defender));
                        return ApplyDamageValue(attacker, defender, damage);
                    }
                );

                Plugin.Logger.LogInfo($"Matrix loaded: Applied={appliedCount}, Skipped={skippedCount}");

                return true;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError($"Failed to load matrix {FilePath}: {ex}");
                return false;
            }
        }



        /// <summary>
        /// Parse attacker headers from CSV into entity types.
        /// Returns nullable array - null entries indicate parsing failures.
        /// </summary>
        protected abstract Nullable<TAttacker>[] ParseAttackerHeaders(string[] headers);

        /// <summary>
        /// Parse defender headers from CSV into entity types.
        /// Returns nullable array - null entries indicate parsing failures.
        /// </summary>
        protected abstract Nullable<TDefender>[] ParseDefenderHeaders(string[] headers);

        /// <summary>
        /// Apply a damage value to the game via the API.
        /// Return true if successful, false if skipped/failed.
        /// </summary>
        protected abstract bool ApplyDamageValue(TAttacker attacker, TDefender defender, int damage);

        /// <summary>
        /// Identity of the game-table cell this matrix cell writes, for TemplateBaseline. Must equal
        /// the key any other writer of the same cell uses (FireAndHealMultipliersConfig). Null = the
        /// cell is not recorded (and so not restored before a re-apply).
        /// </summary>
        protected abstract string BaselineKey(TAttacker attacker, TDefender defender);

        /// <summary>
        /// Read the cell's current RAW game value and return an action that writes it back unchanged
        /// (no multipliers), or null when it cannot be read.
        /// </summary>
        protected abstract Action CaptureRestore(TAttacker attacker, TDefender defender);


        /// <summary>
        /// Validate a damage value before applying.
        /// Override to add custom validation rules.
        /// </summary>
        protected virtual bool ValidateDamageValue(int damage)
        {
            // By default, skip negative values (they indicate invalid/N/A in generated files)
            return damage >= 0;
        }

        /// <summary>
        /// Check if an entity should be skipped (e.g., non-modifiable units).
        /// </summary>
        protected virtual bool ShouldSkipAttacker(TAttacker attacker)
        {
            return false;
        }

        /// <summary>
        /// Check if an entity should be skipped (e.g., non-modifiable units).
        /// </summary>
        protected virtual bool ShouldSkipDefender(TDefender defender)
        {
            return false;
        }

        /// <summary>
        /// Helper to parse enum headers with error handling.
        /// </summary>
        protected Nullable<TEnum>[] ParseEnumHeaders<TEnum>(string[] headers) where TEnum : struct
        {
            var result = new Nullable<TEnum>[headers.Length];

            for (int i = 0; i < headers.Length; i++)
            {
                // Enum.TryParse also accepts any number ("5", "-1") and returns an undefined value, which would index
                // past a table (PR 7 review): only names / numbers of defined members count.
                if (Enum.TryParse<TEnum>(headers[i], out var parsed) && Enum.IsDefined(typeof(TEnum), parsed))
                {
                    result[i] = parsed;
                }
                else
                {
                    Plugin.Logger.LogWarning($"Could not parse header '{headers[i]}' as {typeof(TEnum).Name}");
                    result[i] = null;
                }
            }

            return result;
        }
    }
}

namespace CrusaderDETweaker.Config.DamageMatrix.Core
{
    /// <summary>
    /// TemplateBaseline keys for game-table cells written by more than one writer (a matrix loader
    /// and an init-time multiplier in FireAndHealMultipliersConfig). Both must use these.
    /// </summary>
    internal static class MatrixBaselineKeys
    {
        internal static string UnitFire(SHCDESE.Interop.eChimps unit) => "unitFire|" + unit;
        internal static string BedouinHeal(SHCDESE.Interop.eChimps unit) => "bedouinHeal|" + unit;
        internal static string BuildingFire(SHCDESE.Interop.eStructs building) => "buildingFire|" + building;
    }
}
