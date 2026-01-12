///////////////////////////////////////////////////////////////////////////////////
//
// AutoPlanProst.cs
//
// Demonstration for launching the automated planning script with RapidPlan 
// from the command line. This code can be freely copied and/or modified.
//
// The script takes in patient id as an argument. If none is given it asks user to 
// type in one. The script opens the first course and first CT-image that includes 
// the string "CT_". This script uses hardcoded target name "PTV_High". Next the 
// script gives available linac options and asks which one to use and generates 
// one 6XFFF arc. The jaws are roughly fit to the target structure and prescription 
// set to 20 x 3 Gy. Next the script gives available RapidPlan models and asks
// which one to use.
//
// Applies to: ESAPI v18.1
//
// Written by Antti Aula. This script is based on the code presented during 
// Varian EC301EU course by Matthew Schmidt.
//
// This code is not intended for clinical use.
//
// BUG: You need to press enter twice after the script is done. I am too lazy to 
// figure out why.
//
//////////////////////////////////////////////////////////////////////////////////


using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

// TODO: Replace the following version attributes by creating AssemblyInfo.cs. You can do this in the properties of the Visual Studio project.
[assembly: AssemblyVersion("1.0.0.1")]
[assembly: AssemblyFileVersion("1.0.0.1")]
[assembly: AssemblyInformationalVersion("1.0")]

// TODO: Uncomment the following line if the script requires write access.
[assembly: ESAPIScript(IsWriteable = true)]

namespace VMS.TPS
{
    class Program
    {
        private static string _patientId;

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                if (args.Any()) { _patientId = args.First(); } // patientId as an argument.

                using (Application app = Application.CreateApplication()) // This uses current windows user/password
                {
                    Execute(app);
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.ToString());
            }
            Console.ReadLine();
        }
        static void Execute(Application app)
        {
            // TODO: Add your code here.
            if (string.IsNullOrEmpty(_patientId))
            {
                Console.WriteLine("Enter Patient Id: ");
                _patientId = Console.ReadLine();
            }
            Patient patient = app.OpenPatientById(_patientId);
            if (patient == null)
            {
                Console.WriteLine("Invalid Patient Id");
                return;
            }

            // must have for write-enabled scripting
            patient.BeginModifications();
            Console.WriteLine($"Patient open: {patient.Name}");
            Course course = patient.Courses.FirstOrDefault();

            ExternalPlanSetup plan = course.AddExternalPlanSetup(patient.StructureSets.FirstOrDefault(x => x.Id.Contains("CT_")));
            Console.WriteLine($"Plan {plan.Id} created on course {course.Id}");
            //double[] gantryAngles = new double[] { 215, 260, 310, 0, 50, 100, 145 };

            // define target tructure, here hardcoded for simplicity
            Structure target = plan.StructureSet.Structures.FirstOrDefault(x => x.Id == "PTV_High");

            // ask which linac is used
            int linac = 0;

            foreach (var ln in app.Equipment.GetExternalBeamTreatmentUnits())
            {
                Console.WriteLine($"[{linac}]. {ln.Id}");
                linac++;
            }
            Console.WriteLine("Please choose linac ID");
            int lnSelectNum = Convert.ToInt32(Console.ReadLine());
            var lnID = app.Equipment.GetExternalBeamTreatmentUnits().ElementAt(lnSelectNum);


            // machine ID and beam type
            ExternalBeamMachineParameters machineParameters = new ExternalBeamMachineParameters(lnID.Id, "6X", 1400, "ARC", "FFF");

            //foreach (var ga in gantryAngles)
            //{
            //    Beam b = plan.AddSlidingWindowBeam(machineParameters,
            //        new VRect<double>(-50, -50, 50, 50),
            //        0.0,
            //        ga,
            //        0.0,
            //        target.CenterPoint
            //        );
            //}

            Beam b = plan.AddVMATBeam(machineParameters, new double[180], 330, 181, 179, GantryDirection.Clockwise, 0, target.CenterPoint);
            b.FitCollimatorToStructure(new FitToStructureMargins(10), target, true, true, false);
            b.FitArcOptimizationApertureToCollimatorJaws();

            Console.WriteLine($"{plan.Beams.Count()} beams created for linac {lnID.Id}. MLC type {b.MLC} plan type {b.MLCPlanType}");

            // new to V16.1
            StringBuilder err = new StringBuilder();
            if (plan.SetTargetStructureIfNoDose(target, err)) { Console.WriteLine($"Target volume set: {target.Id}"); }
            {
                plan.SetPrescription(20, new DoseValue(3, DoseValue.DoseUnit.Gy), 1.0);
            }
            Console.WriteLine($"Rx set to {plan.TotalDose} in {plan.NumberOfFractions} fractions");

            // set algorithm versions
            plan.SetCalculationModel(CalculationType.DVHEstimation, "DVH Estimation Algorithm [18.1.1]");
            plan.SetCalculationModel(CalculationType.PhotonOptimization, "PO_18.1.0");
            plan.SetCalculationModel(CalculationType.PhotonVolumeDose, "ACUROS_18.0.1");

            // use rapidplan for optimization
            // allow user to select the RP model.

            int rpNum = 0;

            // the calculation class is new in version 16.1
            // it allows you access to RP models, calculation algorithms and more.

            foreach (var rp in app.Calculation.GetDvhEstimationModelSummaries())
            {
                Console.WriteLine($"[{rpNum}]. {rp.Name}: {rp.TreatmentSite}");
                rpNum++;
            }
            
            int rpNone = rpNum;
            Console.WriteLine($"[{rpNone}]. None");

            Console.WriteLine("Please choose a RP model number");
            int rpSelectNum = Convert.ToInt32(Console.ReadLine());

            if (rpSelectNum != rpNone) // if any RP model chosen
            {
                var rpModel = app.Calculation.GetDvhEstimationModelSummaries().ElementAt(rpSelectNum);

                // for RP we need 2 dictionaries to define our structure and target matching

                Dictionary<string, DoseValue> levels = new Dictionary<string, DoseValue>();
                Dictionary<string, string> matches = new Dictionary<string, string>();

                // match up our RP model structures

                levels.Add(target.Id, plan.TotalDose);
                Console.WriteLine($"Target match {target.Id} {plan.TotalDose.ToString()}");

                levels.Add("Prostate", plan.TotalDose);  // type CTV so needs to have this

                foreach (var s in app.Calculation.GetDvhEstimationModelStructures(rpModel.ModelUID))
                {

                    // many structures will not pass this if statement, and therefore will not be matched.
                    // we try to build our pr models to have a 1:1 relationship with the structure id we use in planning

                    if (plan.StructureSet.Structures.Any(x => x.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        matches.Add(plan.StructureSet.Structures.FirstOrDefault(x => x.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase)).Id, s.Id);
                        Console.WriteLine($"Structure match {plan.StructureSet.Structures.FirstOrDefault(x => x.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase)).Id} and {s.Id}");
                    }
                }

                // used for debug
                //matches.Add("PTV_High", "PTV_High");
                //matches.Add("Prostate", "Prostate");
                //matches.Add("Bladder", "Bladder");
                //matches.Add("Rectum", "Rectum");
                //matches.Add("Femur_L", "Femur_L");
                //matches.Add("Femur_R", "Femur_R");

                Console.WriteLine($"calculating DVH estimations using model {rpModel.Name}");

                var dvhe = plan.CalculateDVHEstimates(rpModel.Name, targetDoseLevels: levels, structureMatches: matches);

                if (dvhe.Success) { Console.WriteLine("DVH Estimation calculated successfully"); }
                else 
                { 
                    Console.WriteLine("DVH Estimation failed.");
                    rpNum = rpNone;                
                }
            }

            if (rpSelectNum == rpNone)  // If None was chosen, set some hardcoded optimization goals
            {
                Console.WriteLine("No RapidPlan model chosen. Using preset optimization goals.");
                plan.OptimizationSetup.AddPointObjective(target, OptimizationObjectiveOperator.Upper, plan.TotalDose*1.01, 0, 150);
                plan.OptimizationSetup.AddPointObjective(target, OptimizationObjectiveOperator.Lower, plan.TotalDose*0.99,100, 150);                             
                // add normal tissue objectives etc.
            }

            // ring creation & optimization goal
            if (!plan.StructureSet.Structures.Any(x => x.Id == "NS_Ring05"))
            {
                var ring = plan.StructureSet.AddStructure("CONTROL", "NS_Ring05");
                // ring.ConvertToHighResolution(); cannot boolean HR & non-HR structures.
                ring.SegmentVolume = target.SegmentVolume.Margin(5).Sub(target);
                Console.WriteLine("Ring structure created");
            }
            plan.OptimizationSetup.AddPointObjective(plan.StructureSet.Structures.FirstOrDefault(x => x.Id == "NS_Ring05"),
                OptimizationObjectiveOperator.Upper, plan.TotalDose*0.95, 0, 100);
                        
            Console.WriteLine("Optimizing");
            //var opt = plan.Optimize(100);  // optimize method has many overloads, but does not handle every scenario. This is used if IMRT

            var opt = plan.OptimizeVMAT();
            if (opt.Success) { Console.WriteLine("Optimization successful."); }
            else { Console.WriteLine("Optimization failed"); }

            //var dose = plan.CalculateLeafMotionsAndDose();  // with IMRT you must also calculate leaf motions. With VMAT CalculateDose() is enough.

            var dose = plan.CalculateDose();
            if (dose.Success) { Console.WriteLine($"Dose calculation successful. Max Dose: {plan.Dose.DoseMax3D}"); }
            else { Console.WriteLine("Dose calculation failed"); }
                        
            Console.WriteLine("Saving modifications");
            app.SaveModifications();  //make sure to save modifications!!
        }
    }
}
