using Microsoft.EntityFrameworkCore;
using SmartClinic.Web.Models;
using S = SmartClinic.Web.Models.InteractionSeverity;

namespace SmartClinic.Web.Data;

/// <summary>
/// Sprint 4 #15: starting set of well-known drug interaction rules. Each rule links two groups of generic names.
/// It only runs when the table is empty; afterwards the admin owns the list (Drug Interactions page). This is decision support
/// for the doctor, not a complete pharmacology database.
/// </summary>
public static class DrugInteractionSeeder
{
    private static readonly Dictionary<string, string> G = new()
    {
        ["NSAIDs"] = "ibuprofen,diclofenac,naproxen,ketorolac,indomethacin,piroxicam,celecoxib,etoricoxib,aceclofenac,mefenamic,meloxicam,nimesulide,flurbiprofen,ketoprofen",
        ["Warfarin"] = "warfarin",
        ["DOACs"] = "rivaroxaban,apixaban,dabigatran,edoxaban",
        ["Antiplatelets"] = "aspirin,clopidogrel,ticagrelor,prasugrel",
        ["Aspirin"] = "aspirin",
        ["ACE inhibitors"] = "enalapril,lisinopril,ramipril,captopril,perindopril,benazepril",
        ["ARBs"] = "losartan,valsartan,telmisartan,candesartan,irbesartan,olmesartan",
        ["ACE inhibitors / ARBs"] = "enalapril,lisinopril,ramipril,captopril,perindopril,benazepril,losartan,valsartan,telmisartan,candesartan,irbesartan,olmesartan",
        ["Potassium-raising drugs"] = "spironolactone,eplerenone,amiloride,triamterene,potassium chloride",
        ["Simvastatin / lovastatin"] = "simvastatin,lovastatin",
        ["Other statins"] = "atorvastatin,rosuvastatin,pravastatin",
        ["Statins"] = "simvastatin,lovastatin,atorvastatin,rosuvastatin,pravastatin",
        ["Fibrate"] = "gemfibrozil",
        ["Macrolides"] = "clarithromycin,erythromycin",
        ["Azole antifungals"] = "ketoconazole,itraconazole,fluconazole,voriconazole",
        ["Strong azoles"] = "ketoconazole,itraconazole,voriconazole",
        ["Fluoroquinolones"] = "ciprofloxacin,levofloxacin,norfloxacin,ofloxacin,moxifloxacin",
        ["Ciprofloxacin"] = "ciprofloxacin",
        ["Corticosteroids"] = "prednisolone,prednisone,dexamethasone,hydrocortisone,methylprednisolone,betamethasone",
        ["SSRIs"] = "fluoxetine,sertraline,paroxetine,citalopram,escitalopram,fluvoxamine",
        ["MAO inhibitors"] = "phenelzine,tranylcypromine,selegiline,moclobemide,isocarboxazid",
        ["Tramadol / pethidine"] = "tramadol,pethidine",
        ["Tramadol"] = "tramadol",
        ["Opioids"] = "tramadol,codeine,morphine,pethidine,fentanyl,oxycodone,tapentadol",
        ["Benzodiazepines"] = "diazepam,alprazolam,clonazepam,lorazepam,midazolam,bromazepam",
        ["Nitrates"] = "isosorbide,nitroglycerin,glyceryl trinitrate,nicorandil",
        ["PDE5 inhibitors"] = "sildenafil,tadalafil,vardenafil",
        ["Methotrexate"] = "methotrexate",
        ["Trimethoprim / co-trimoxazole"] = "trimethoprim,co-trimoxazole,cotrimoxazole,sulfamethoxazole",
        ["Metronidazole / tinidazole"] = "metronidazole,tinidazole",
        ["Digoxin"] = "digoxin",
        ["Amiodarone"] = "amiodarone",
        ["Verapamil / diltiazem"] = "verapamil,diltiazem",
        ["Beta blockers"] = "atenolol,metoprolol,propranolol,bisoprolol,carvedilol,nebivolol,labetalol",
        ["Lithium"] = "lithium",
        ["Thiazide diuretics"] = "hydrochlorothiazide,chlorthalidone,indapamide,bendroflumethiazide",
        ["Loop / thiazide diuretics"] = "furosemide,bumetanide,torsemide,hydrochlorothiazide,chlorthalidone,indapamide,bendroflumethiazide",
        ["Theophylline"] = "theophylline,aminophylline",
        ["Omeprazole / esomeprazole"] = "omeprazole,esomeprazole",
        ["Clopidogrel"] = "clopidogrel",
        ["Amlodipine"] = "amlodipine",
        ["Azathioprine / mercaptopurine"] = "azathioprine,mercaptopurine",
        ["Allopurinol"] = "allopurinol",
        ["Tetracyclines"] = "doxycycline,tetracycline,minocycline",
        ["Antacids / calcium / iron"] = "antacid,aluminium hydroxide,aluminum hydroxide,magnesium hydroxide,calcium carbonate,sucralfate,ferrous,iron",
        ["Levothyroxine"] = "levothyroxine,thyroxine",
        ["Sulfonylureas"] = "glibenclamide,glyburide,glimepiride,gliclazide,glipizide",
        ["Fluconazole"] = "fluconazole"
    };

    private static readonly (string A, string B, S Sev, string Effect, string Mgmt)[] Rules =
    {
        ("Warfarin","NSAIDs",S.Major,"Much higher risk of serious bleeding (stomach and elsewhere).","Avoid. If an NSAID is unavoidable use the lowest dose for the shortest time with a stomach protector, and check INR."),
        ("Warfarin","Antiplatelets",S.Major,"Higher risk of bleeding.","Use together only when clearly needed; monitor INR and watch for bleeding."),
        ("Warfarin","DOACs",S.Major,"Two anticoagulants together: serious bleeding risk.","Do not combine. Use one anticoagulant."),
        ("Warfarin","Fluoroquinolones",S.Major,"INR can rise and bleeding risk increases.","Check INR within 3-5 days of starting; consider another antibiotic."),
        ("Warfarin","Macrolides",S.Major,"INR can rise sharply.","Check INR closely or choose another antibiotic."),
        ("Warfarin","Azole antifungals",S.Major,"INR rises; bleeding risk increases.","Reduce warfarin dose and monitor INR closely, or avoid."),
        ("Warfarin","Metronidazole / tinidazole",S.Major,"INR rises; bleeding risk increases.","Monitor INR closely; a warfarin dose reduction is often needed."),
        ("Warfarin","Trimethoprim / co-trimoxazole",S.Major,"INR rises; bleeding risk increases.","Avoid if possible; otherwise monitor INR closely."),
        ("Warfarin","Amiodarone",S.Major,"INR rises; effect lasts for weeks.","Reduce warfarin dose and monitor INR frequently."),
        ("Warfarin","SSRIs",S.Moderate,"Slightly higher risk of bleeding.","Monitor for bleeding and INR."),
        ("DOACs","Antiplatelets",S.Major,"Higher risk of bleeding.","Use together only when clearly needed and review regularly."),
        ("DOACs","NSAIDs",S.Major,"Higher risk of bleeding.","Avoid NSAIDs; use paracetamol for pain if suitable."),
        ("DOACs","Strong azoles",S.Major,"The anticoagulant level in the blood rises: bleeding risk.","Avoid the combination."),
        ("NSAIDs","NSAIDs",S.Moderate,"Two NSAIDs together: no extra benefit, more stomach and kidney harm.","Use only one NSAID."),
        ("NSAIDs","Aspirin",S.Moderate,"More stomach bleeding; some NSAIDs weaken aspirin's heart protection.","Avoid regular combination; separate the doses if both are needed."),
        ("NSAIDs","Clopidogrel",S.Moderate,"Higher risk of bleeding.","Avoid if possible; add a stomach protector."),
        ("NSAIDs","Corticosteroids",S.Moderate,"Higher risk of stomach ulcer and bleeding.","Use a stomach protector and the shortest course."),
        ("NSAIDs","SSRIs",S.Moderate,"Higher risk of stomach bleeding.","Consider a stomach protector or paracetamol instead."),
        ("NSAIDs","ACE inhibitors / ARBs",S.Moderate,"Weaker blood pressure control and risk of kidney injury.","Monitor kidney function and blood pressure; keep the patient hydrated."),
        ("NSAIDs","Loop / thiazide diuretics",S.Moderate,"The diuretic works less and the kidneys can be harmed.","Monitor kidney function, blood pressure and fluid status."),
        ("NSAIDs","Methotrexate",S.Major,"Methotrexate level rises: bone marrow and kidney toxicity.","Avoid, especially with high-dose methotrexate."),
        ("NSAIDs","Lithium",S.Major,"Lithium level rises: toxicity.","Avoid; if needed monitor lithium levels."),
        ("NSAIDs","Fluoroquinolones",S.Moderate,"Higher risk of seizures.","Use with caution, especially in epilepsy or the elderly."),
        ("Antiplatelets","SSRIs",S.Moderate,"Higher risk of bleeding.","Monitor for bleeding; consider a stomach protector."),
        ("Clopidogrel","Omeprazole / esomeprazole",S.Moderate,"Clopidogrel may work less well.","Use pantoprazole instead."),
        ("ACE inhibitors","ARBs",S.Major,"Dual blockade: high potassium, low blood pressure and kidney injury.","Avoid the combination."),
        ("ACE inhibitors / ARBs","Potassium-raising drugs",S.Major,"High potassium in the blood (can cause dangerous heart rhythm).","Avoid, or monitor potassium and kidney function closely."),
        ("Potassium-raising drugs","Potassium-raising drugs",S.Major,"High potassium in the blood.","Avoid combining; monitor potassium."),
        ("ACE inhibitors / ARBs","Trimethoprim / co-trimoxazole",S.Moderate,"High potassium in the blood.","Monitor potassium, especially in the elderly or with kidney disease."),
        ("ACE inhibitors / ARBs","Lithium",S.Major,"Lithium level rises: toxicity.","Monitor lithium levels closely or avoid."),
        ("Lithium","Thiazide diuretics",S.Major,"Lithium level rises: toxicity.","Avoid or monitor lithium levels closely."),
        ("Simvastatin / lovastatin","Macrolides",S.Contraindicated,"Very high statin level: serious muscle damage (rhabdomyolysis).","Do not combine. Stop the statin during the antibiotic course or choose another antibiotic."),
        ("Simvastatin / lovastatin","Strong azoles",S.Contraindicated,"Very high statin level: serious muscle damage (rhabdomyolysis).","Do not combine."),
        ("Other statins","Macrolides",S.Moderate,"Higher statin level: muscle pain and damage.","Consider a short statin break or another antibiotic."),
        ("Other statins","Strong azoles",S.Moderate,"Higher statin level: muscle pain and damage.","Monitor for muscle pain; consider a dose reduction."),
        ("Simvastatin / lovastatin","Amiodarone",S.Moderate,"Higher statin level: muscle damage.","Limit simvastatin to 20 mg daily."),
        ("Simvastatin / lovastatin","Verapamil / diltiazem",S.Moderate,"Higher statin level: muscle damage.","Limit simvastatin to 10-20 mg daily."),
        ("Simvastatin / lovastatin","Amlodipine",S.Moderate,"Higher statin level.","Limit simvastatin to 20 mg daily."),
        ("Statins","Fibrate",S.Major,"Higher risk of muscle damage.","Avoid gemfibrozil with statins; fenofibrate is safer."),
        ("Digoxin","Amiodarone",S.Major,"Digoxin level rises: toxicity.","Halve the digoxin dose and monitor levels."),
        ("Digoxin","Verapamil / diltiazem",S.Major,"Digoxin level rises and the heart rate can fall too far.","Monitor digoxin level and heart rate."),
        ("Digoxin","Macrolides",S.Major,"Digoxin level rises: toxicity.","Monitor digoxin level or choose another antibiotic."),
        ("Digoxin","Loop / thiazide diuretics",S.Moderate,"Low potassium makes digoxin toxicity more likely.","Monitor potassium."),
        ("Beta blockers","Verapamil / diltiazem",S.Major,"Heart rate and blood pressure can fall too far; heart block.","Avoid, or monitor heart rate and ECG closely."),
        ("Fluoroquinolones","Corticosteroids",S.Moderate,"Higher risk of tendon rupture.","Stop the antibiotic at the first tendon pain."),
        ("Ciprofloxacin","Theophylline",S.Major,"Theophylline level rises: seizures and heart rhythm problems.","Avoid, or reduce the theophylline dose and monitor levels."),
        ("Fluoroquinolones","Amiodarone",S.Major,"Higher risk of dangerous heart rhythm (QT prolongation).","Avoid the combination."),
        ("Fluoroquinolones","Sulfonylureas",S.Moderate,"Blood sugar can fall too low.","Monitor blood sugar."),
        ("Fluconazole","Sulfonylureas",S.Moderate,"Blood sugar can fall too low.","Monitor blood sugar; reduce the sulfonylurea dose if needed."),
        ("Fluoroquinolones","Antacids / calcium / iron",S.Moderate,"The antibiotic is absorbed less and may fail.","Give the antibiotic 2 hours before or 6 hours after the antacid or mineral."),
        ("Tetracyclines","Antacids / calcium / iron",S.Moderate,"The antibiotic is absorbed less and may fail.","Separate the doses by 2-3 hours."),
        ("Levothyroxine","Antacids / calcium / iron",S.Moderate,"Levothyroxine is absorbed less.","Take levothyroxine at least 4 hours apart; check thyroid tests."),
        ("Macrolides","Theophylline",S.Moderate,"Theophylline level rises.","Monitor levels or choose another antibiotic."),
        ("SSRIs","MAO inhibitors",S.Contraindicated,"Serotonin syndrome (fever, agitation, rigidity) can be fatal.","Never combine. Leave at least 2 weeks between stopping one and starting the other (5 weeks after fluoxetine)."),
        ("SSRIs","Tramadol",S.Major,"Serotonin syndrome and seizure risk.","Avoid; choose another pain medicine."),
        ("Tramadol / pethidine","MAO inhibitors",S.Contraindicated,"Serotonin syndrome and severe reactions.","Do not combine."),
        ("Opioids","Benzodiazepines",S.Major,"Deep sedation, slow breathing, coma and death.","Avoid; if unavoidable use the lowest doses and shortest time and warn about driving and alcohol."),
        ("Nitrates","PDE5 inhibitors",S.Contraindicated,"Severe drop in blood pressure; can be fatal.","Do not combine. Wait at least 24-48 hours between them."),
        ("Methotrexate","Trimethoprim / co-trimoxazole",S.Major,"Serious bone marrow suppression.","Avoid the combination."),
        ("Azathioprine / mercaptopurine","Allopurinol",S.Major,"Toxic level of azathioprine: bone marrow suppression.","Reduce the azathioprine dose to a quarter and monitor blood counts."),
        ("Beta blockers","Sulfonylureas",S.Minor,"A beta blocker can hide the warning signs of low blood sugar.","Prefer a cardioselective beta blocker; teach the patient the other signs.")
    };

    public static async Task SeedAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        if (await db.DrugInteractions.AnyAsync()) return;

        foreach (var r in Rules)
        {
            db.DrugInteractions.Add(new DrugInteraction
            {
                GroupA = r.A, TermsA = G[r.A], GroupB = r.B, TermsB = G[r.B],
                Severity = r.Sev, Effect = r.Effect, Management = r.Mgmt, IsActive = true
            });
        }
        await db.SaveChangesAsync();
    }
}
