using SmartClinic.Web.Models;
using SmartClinic.Web.Repositories;

namespace SmartClinic.Web.Data;

/// <summary>Starter lab catalog (only when the catalog is empty). Admin can add, edit or switch tests off afterwards.</summary>
public static class LabCatalogSeeder
{
    public static async Task SeedAsync(IServiceProvider sp)
    {
        var lab = sp.GetRequiredService<ILabRepository>();
        if (await lab.AnyTestsAsync()) return;

        // code, name, category, sample, price (BDT), turnaround hours, fasting, description
        var rows = new (string Code, string Name, string Category, string Sample, decimal Price, int Hours, bool Fasting, string Desc)[]
        {
            ("CBC", "Complete Blood Count (CBC)", "Hematology", "Blood", 450, 6, false, "Red cells, white cells, hemoglobin and platelets."),
            ("ESR", "Erythrocyte Sedimentation Rate (ESR)", "Hematology", "Blood", 200, 6, false, "General marker of inflammation."),
            ("HB", "Hemoglobin (Hb%)", "Hematology", "Blood", 150, 4, false, "Checks for anemia."),
            ("BGRH", "Blood Group & Rh Factor", "Hematology", "Blood", 150, 4, false, "ABO group and Rh type."),
            ("PLT", "Platelet Count", "Hematology", "Blood", 250, 6, false, "Counts platelets (dengue follow-up)."),
            ("FBS", "Fasting Blood Sugar (FBS)", "Biochemistry", "Blood", 150, 6, true, "Blood glucose after 8 hours of fasting."),
            ("RBS", "Random Blood Sugar (RBS)", "Biochemistry", "Blood", 150, 4, false, "Blood glucose at any time of day."),
            ("HBA1C", "HbA1c", "Biochemistry", "Blood", 1100, 24, false, "Average blood sugar over about 3 months."),
            ("CREAT", "Serum Creatinine", "Biochemistry", "Blood", 300, 12, false, "Kidney function."),
            ("UREA", "Blood Urea Nitrogen (BUN)", "Biochemistry", "Blood", 300, 12, false, "Kidney function."),
            ("URIC", "Serum Uric Acid", "Biochemistry", "Blood", 350, 12, false, "Gout and kidney stones."),
            ("LFT", "Liver Function Test (LFT)", "Biochemistry", "Blood", 1200, 24, false, "ALT, AST, bilirubin, albumin and more."),
            ("LIPID", "Lipid Profile", "Biochemistry", "Blood", 1000, 24, true, "Cholesterol, HDL, LDL and triglycerides (10-12 hours fasting)."),
            ("TSH", "Thyroid Stimulating Hormone (TSH)", "Hormones", "Blood", 800, 24, false, "Thyroid function screening."),
            ("FT4", "Free T4", "Hormones", "Blood", 900, 24, false, "Thyroid hormone level."),
            ("VITD", "Vitamin D (25-OH)", "Hormones", "Blood", 2800, 48, false, "Vitamin D status."),
            ("URE", "Urine Routine Examination", "Urine & Stool", "Urine", 200, 4, false, "Physical, chemical and microscopic urine check."),
            ("URC", "Urine Culture & Sensitivity", "Urine & Stool", "Urine", 800, 72, false, "Finds the germ in a urine infection and the right antibiotic."),
            ("STOOL", "Stool Routine Examination", "Urine & Stool", "Stool", 200, 6, false, "Parasites, blood and other findings."),
            ("BCUL", "Blood Culture & Sensitivity", "Microbiology", "Blood", 1500, 72, false, "Detects bloodstream infection."),
            ("DENGUE", "Dengue NS1 Antigen", "Serology", "Blood", 1200, 6, false, "Early dengue detection (first 5 days of fever)."),
            ("HBSAG", "Hepatitis B Surface Antigen (HBsAg)", "Serology", "Blood", 500, 12, false, "Screens for hepatitis B infection."),
            ("CXR", "Chest X-Ray (PA view)", "Imaging", "None", 600, 4, false, "Lungs and heart outline."),
            ("USGWA", "Ultrasonography - Whole Abdomen", "Imaging", "None", 1800, 6, false, "Liver, kidneys, gallbladder and other organs."),
            ("ECG", "Electrocardiogram (ECG)", "Imaging", "None", 400, 1, false, "Heart rhythm and electrical activity.")
        };

        lab.AddTests(rows.Select(r => new LabTest
        {
            Code = r.Code, Name = r.Name, Category = r.Category, SampleType = r.Sample, Price = r.Price,
            TurnaroundHours = r.Hours, RequiresFasting = r.Fasting, Description = r.Desc, IsActive = true
        }));
        await lab.SaveAsync();
    }
}
