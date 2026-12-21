using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingParityEditValidation
    {
        [MenuItem("Tools/Project Z/Hunting/Run All Edit Checks")]
        public static void Run()
        {
            var outcomes = new List<string>();
            int failures = 0;
            void Check(string name, Action test)
            {
                try { test(); outcomes.Add("PASS " + name); }
                catch (Exception error) { failures++; outcomes.Add("FAIL " + name + ": " + error); }
            }
            Check("Native rope oracle and capture profiles", HuntingCaptureBalanceValidation.Validate);
            Check("Session timeline and archive recovery", HuntingSessionValidation.Validate);
            Check("Gun inventory and cadence", () => HuntingEquipmentValidation.ValidateGunContracts());
            string path = Path.GetFullPath("../Document/Validation/Hunting_Parity_EditChecks.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, outcomes);
            if (failures > 0) throw new InvalidOperationException(failures + " edit checks failed. See " + path);
            Debug.Log("[Hunting][Validation] All edit checks passed. Play Mode and original unknown parameters remain separate checks.");
        }
    }
}
