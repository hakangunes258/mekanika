namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// Centralized module metadata and relationships service
/// Provides module information, descriptions, keywords, and related calculator suggestions
/// </summary>
public class ModuleMetadataService
{
    private readonly Dictionary<string, ModuleInfo> _modules;

    public ModuleMetadataService()
    {
        _modules = InitializeModules();
    }

    /// <summary>
    /// Get module information by key
    /// </summary>
    /// <param name="moduleKey">Module key (e.g., "key-connection")</param>
    /// <returns>Module information or empty ModuleInfo if not found</returns>
    public ModuleInfo GetModule(string moduleKey)
    {
        return _modules.GetValueOrDefault(moduleKey) ?? new ModuleInfo();
    }

    /// <summary>The page at a route such as "/key-connection", or null when there is none.</summary>
    public ModuleInfo? FindByRoute(string route)
        => _modules.Values.FirstOrDefault(m => m.Route == route);

    /// <summary>
    /// Get related calculators for a given module
    /// </summary>
    /// <param name="moduleKey">Current module key</param>
    /// <param name="count">Number of related modules to return</param>
    /// <returns>List of related modules</returns>
    public List<ModuleInfo> GetRelatedModules(string moduleKey, int count = 3)
    {
        var module = GetModule(moduleKey);
        return module.RelatedModules
            .Select(key => GetModule(key))
            .Where(m => !string.IsNullOrEmpty(m.Key))
            .Take(count)
            .ToList();
    }

    /// <summary>How many calculators there are: every module but the databases and information pages.</summary>
    public int CalculatorCount => GetAllModules().Count(m => m.Category != "Reference");

    /// <summary>
    /// Get all calculator modules (excludes utility pages)
    /// </summary>
    /// <returns>List of all calculator modules</returns>
    public List<ModuleInfo> GetAllModules()
    {
        return _modules.Values
            .Where(m => m.Category != "Utility" && m.Category != "Information")
            .OrderBy(m => m.Category)
            .ThenBy(m => m.Name)
            .ToList();
    }

    /// <summary>
    /// Initialize all module definitions
    /// </summary>
    private Dictionary<string, ModuleInfo> InitializeModules()
    {
        return new Dictionary<string, ModuleInfo>
        {
            // ========== SHAFT-HUB CONNECTIONS ==========

            ["key-connection"] = new ModuleInfo
            {
                Key = "key-connection",
                Name = "Parallel Key Calculator",
                Route = "/key-connection",
                Category = "Shaft-Hub Connections",
                Icon = "🔑",
                Description = "Design and verify parallel key connections with DIN 6885 key and keyway dimensions. Calculate surface pressure, shear stress, safety factors, and the required key length for reliable torque transmission.",
                Keywords = "key connection, keyway, DIN 6885, parallel key, shaft key, feather key, power transmission, torque transmission, key design",
                RelatedModules = new[] { "interference-fit", "taper-fit", "clamp-connection" },
                // false since Dec 2026. The description, keywords and this list used to claim
                // DIN 6892 for the strength check, and the engine does not implement it: the
                // allowables are 0,9 R_e (pressure, against the weaker of part and key) and
                // 0,6 R_e (shear) practice values, not 6892's support and hardness factors,
                // equivalent torque or its cast-iron treatment. The page's own FAQ already said
                // so; the public claim now agrees with it. The 1,3 d load-bearing length limit
                // IS taken from 6892's guidance and is the one piece of it in the engine.
                // Promote back only with DIN 6892 to hand and its method implemented.
                IsVerified = false,
                VerificationStandards = new[] { "DIN 6885", "ISO 773" },
                HasVideo = false
            },

            ["interference-fit"] = new ModuleInfo
            {
                Key = "interference-fit",
                Name = "Interference Fit Calculator",
                Route = "/interference-fit",
                Category = "Shaft-Hub Connections",
                Icon = "🔧",
                Description = "Calculate press fits and shrink fits according to DIN 7190. Analyze contact pressure, assembly forces, stresses, and safety factors for cylindrical interference joints.",
                Keywords = "interference fit, press fit, shrink fit, hub shaft connection, contact pressure, DIN 7190, assembly force",
                RelatedModules = new[] { "taper-fit", "key-connection", "clamp-connection" },
                IsVerified = true,
                VerificationStandards = new[] { "DIN 7190", "ISO 286" },
                HasVideo = false
            },

            ["taper-fit"] = new ModuleInfo
            {
                Key = "taper-fit",
                Name = "Taper Fit Calculator",
                Route = "/taper-fit",
                Category = "Shaft-Hub Connections",
                Icon = "📐",
                Description = "Design conical taper connections with standard ratios (1:10, 1:20, Morse). Calculate contact pressure, axial force requirements, self-locking conditions, and safety factors.",
                Keywords = "taper fit, cone connection, taper joint, morse taper, locking assembly, contact pressure, self-locking",
                RelatedModules = new[] { "interference-fit", "key-connection", "clamp-connection" },
                IsVerified = true,
                VerificationStandards = new[] { "DIN 1448", "DIN 254" },
                HasVideo = false
            },

            ["clamp-connection"] = new ModuleInfo
            {
                Key = "clamp-connection",
                Name = "Clamp Connection Calculator",
                Route = "/clamp-connection",
                Category = "Shaft-Hub Connections",
                Icon = "🔒",
                Description = "Design shaft clamping hubs for frictional torque and axial load transmission. Calculate bolt preload, contact pressure, and transmission capacity.",
                Keywords = "clamp connection, shaft clamp, clamping hub, friction connection, bolt preload, torque transmission",
                RelatedModules = new[] { "single-bolt", "interference-fit", "key-connection" },
                // Not verified: the contact model assumes a SPLIT hub (both joints
                // bolted). A single-slit collar additionally acts as a lever hinged
                // at the slot root, which is not modelled - results are optimistic
                // for that case.
                IsVerified = false,
                // DIN 703 removed: it is the shaft-collar (Stellringe) standard and has
                // nothing to do with a clamped hub. The bolt follows VDI 2230; the
                // friction/contact model is general machine design.
                VerificationStandards = new[] { "VDI 2230", "Roloff/Matek" },
                HasVideo = false
            },

            // ========== FASTENERS ==========

            ["single-bolt"] = new ModuleInfo
            {
                Key = "single-bolt",
                Name = "Single Bolt Calculator",
                Route = "/single-bolt",
                Category = "Fasteners",
                Icon = "🔩",
                Description = "Analyze single bolt connections under axial and shear loads, based on VDI 2230. Calculate preload, clamping force, stresses, and joint safety factors.",
                Keywords = "bolt calculation, fastener, preload, clamping force, VDI 2230, bolt joint, screw connection, bolt design",
                RelatedModules = new[] { "clamp-connection", "key-connection", "boltdatabase" },
                // Not verified (Dec 2026 report): two stiffness terms are NOT VDI 2230 -
                // the washer support area cut to 30 % and a 4 % per-interface addition to
                // the plate compliance, both fitted to a commercial package with no
                // reference report kept. sigma_ASV is a diameter step scaled by strength
                // class and halved above Rz 16, not VDI's expression; thread stripping is
                // a practice minimum engagement, not R9; the eccentric branch R3-R5 is not
                // implemented. All of it is stated on the results page.
                IsVerified = false,
                VerificationStandards = new[] { "VDI 2230", "ISO 898" },
                HasVideo = false
            },

            // ========== TOLERANCES ==========

            ["limits-fits"] = new ModuleInfo
            {
                Key = "limits-fits",
                Name = "Limits and Fits Calculator",
                Route = "/limits-fits",
                Category = "Tolerances",
                Icon = "📏",
                Description = "ISO 286 limits and fits calculator. Limit deviations of any hole or shaft tolerance class, A to ZC and a to zc, IT01 to IT18, up to 3150 mm, and the clearance, transition or interference fit they make, with the preferable fits of ISO 286-1.",
                Keywords = "limits and fits, ISO 286, tolerance class, H7 g6, hole basis, shaft basis, clearance fit, interference fit, transition fit, IT grade, fundamental deviation, shaft tolerance, hole tolerance",
                RelatedModules = new[] { "tolerance-stack-up", "interference-fit", "key-connection" },
                // Verified: the engine is the standard's own tables and reading rules, not a
                // model. Tests/Iso286Tests.cs reproduces every worked example ISO 286-1:2010
                // prints (4.3.2.4, 4.3.2.5, 4.3.3 and the three Annex B fits) to the
                // micrometre, and sweeps every class at every size range for
                // upper - lower = IT and for the hole/shaft mirror rule. One printed value is
                // deliberately not used - shaft ef above 18 up to 30 mm - and the reason is in
                // Services/Iso286.cs and on the results page.
                IsVerified = true,
                VerificationStandards = new[] { "ISO 286-1:2010" },
                HasVideo = false
            },

            ["o-ring"] = new ModuleInfo
            {
                Key = "o-ring",
                Name = "O-Ring Groove Calculator",
                Route = "/o-ring",
                Category = "Seals",
                Icon = "⭕",
                Description = "Free O-ring groove calculator for piston, rod and face seals. Squeeze, stretch, gland fill and extrusion with every tolerance, parts off-centre, cold and hot. Suggests groove dimensions and the AS568 / ISO 3601-1 size.",
                Keywords = "o-ring calculator, o-ring groove calculator, o-ring gland design, o-ring squeeze, o-ring compression, o-ring stretch, gland fill, o-ring size chart, AS568, ISO 3601, extrusion gap, back-up ring, face seal, piston seal, rod seal",
                RelatedModules = new[] { "limits-fits", "tolerance-stack-up", "interference-fit" },
                // Not verified. Tests/ORingTests.cs compares two glands with a seal manufacturer's
                // calculator, but ISO 3601-2 was not to hand: the recommended ranges are the ones
                // manufacturers publish for it. The extrusion limits are read off a published
                // chart and the squeeze force is an estimate from the hardness.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 3601-1", "AS568", "ISO 286-1" },
                HasVideo = false
            },

            ["tolerance-stack-up"] = new ModuleInfo
            {
                Key = "tolerance-stack-up",
                Name = "Tolerance Stack-Up Calculator",
                Route = "/tolerance-stack-up",
                Category = "Tolerances",
                Icon = "📏",
                Description = "Free tolerance stack-up calculator for a linear dimension chain. Worst-case and statistical (RSS) range with mean shift, thermal expansion of each part at assembly, cold and hot, ISO 286 and ISO 2768-1 tolerances, and the contribution of each dimension.",
                Keywords = "tolerance stack-up, tolerance analysis, worst case, RSS, root sum square, statistical tolerancing, dimension chain, thermal expansion, mean shift, ISO 286, ISO 2768, gap analysis",
                RelatedModules = new[] { "limits-fits", "interference-fit", "single-bolt" },
                // Not verified against an outside report: none has been run. The arithmetic is
                // checked by identities (full mean shift = worst case, none = plain RSS), by the
                // ISO 286 fits and by a simulation in Tests/ToleranceStackTests.cs. What stays a
                // model is the rate outside the requirement, which takes the closing dimension
                // as normally distributed. ISO 2768-1 is the 1989 edition, read off its public
                // Indian adoption; the edition replacing it has not been compared.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 286-1:2010", "ISO 2768-1:1989" },
                HasVideo = false
            },

            ["boltdatabase"] = new ModuleInfo
            {
                Key = "boltdatabase",
                Name = "Bolt Database",
                Route = "/boltdatabase",
                Category = "Reference",
                Icon = "🗄️",
                Description = "Comprehensive database of metric bolt grades, dimensions, and properties. ISO 4014 hex bolts, DIN 912 socket head cap screws, and strength grades.",
                Keywords = "bolt database, metric bolts, ISO 4014, DIN 912, bolt dimensions, bolt grades, fastener properties",
                RelatedModules = new[] { "single-bolt", "materials", "clamp-connection" },
                IsVerified = true,
                VerificationStandards = new[] { "ISO 4014", "DIN 912", "ISO 898" },
                HasVideo = false
            },

            // ========== BEARINGS ==========

            ["ball-bearing"] = new ModuleInfo
            {
                Key = "ball-bearing",
                Name = "Ball Bearing Life Calculator",
                Route = "/ball-bearing",
                Category = "Bearings",
                Icon = "🔘",
                Description = "Ball bearing life from the ISO 281 basic rating life (L10, L10h) with the a1 reliability factor, plus the ISO 76 static safety check. Deep groove and angular contact bearings, equivalent loads and operating hours.",
                Keywords = "ball bearing, bearing life, L10 life, ISO 281, deep groove bearing, angular contact bearing, bearing calculation",
                RelatedModules = new[] { "roller-bearing", "bearings", "gear-pair" },
                // NOT verified, and DIN 26281 is gone from the list rather than left
                // standing: that standard is ISO/TS 16281's modified REFERENCE rating
                // life for universally loaded bearings - internal load distribution,
                // misalignment - and none of it is implemented. What is implemented is
                // the ISO 281 basic rating life with a1 and the ISO 76 static check,
                // which the description now says. aISO, the lubrication film, the
                // contamination factor and the fatigue load limit are out of scope and
                // the results card says so; the symbol is deliberately L_na, not L_nah,
                // because the latter would imply a1 AND aISO.
                //
                // Two model simplifications of its own, both stated on the page: the 15
                // degree angular contact series uses one catalogue e/X/Y pair across the
                // whole i*Fa/C0 range, where ISO 281 makes them depend on it; and a
                // matched pair's LIFE is computed as one bearing carrying the whole load
                // (its static side does use the pair's X0/Y0 and 2*C0).
                IsVerified = false,
                VerificationStandards = new[] { "ISO 281", "ISO 76", "DIN 628" },
                HasVideo = false
            },

            ["roller-bearing"] = new ModuleInfo
            {
                Key = "roller-bearing",
                Name = "Roller Bearing Life Calculator",
                Route = "/roller-bearing",
                Category = "Bearings",
                Icon = "🛞",
                Description = "Roller bearing life from the ISO 281 basic rating life (L10, L10h) with the a1 reliability factor, plus the ISO 76 static safety check. Cylindrical roller bearings under radial load and tapered roller bearings under combined load.",
                Keywords = "roller bearing, cylindrical bearing, tapered roller bearing, bearing life, ISO 281, bearing calculation, combined loads",
                RelatedModules = new[] { "ball-bearing", "bearings", "gear-pair" },
                // NOT verified, for the same reasons as ball-bearing above: DIN 26281 is
                // ISO/TS 16281's modified reference rating life and is not implemented,
                // so it is off the list; aISO, lubrication, contamination and the fatigue
                // load limit are out of scope. Its own simplification is the tapered
                // pair: a single tapered roller bearing generates 0,5*Fr/Y of axial force
                // itself, and this module takes Fa as entered rather than resolving the
                // O or X arrangement, so a life computed at Fa = 0 is optimistic. The
                // page warns about exactly that, with the figure.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 281", "ISO 76", "DIN 720" },
                HasVideo = false
            },

            ["bearings"] = new ModuleInfo
            {
                Key = "bearings",
                Name = "Bearing Database",
                Route = "/bearings",
                Category = "Reference",
                Icon = "🗄️",
                Description = "Standard rolling bearing catalog with dimensions, load ratings, and specifications. Deep groove ball bearings, cylindrical roller bearings, and more.",
                Keywords = "bearing database, bearing catalog, bearing dimensions, load ratings, bearing specifications",
                RelatedModules = new[] { "ball-bearing", "roller-bearing", "materials" },
                IsVerified = true,
                VerificationStandards = new[] { "ISO 15", "DIN 625" },
                HasVideo = false
            },

            // ========== SPRINGS ==========

            ["compression-spring"] = new ModuleInfo
            {
                Key = "compression-spring",
                Name = "Compression Spring Calculator",
                Route = "/compression-spring",
                Category = "Springs",
                Icon = "🌀",
                Description = "Helical compression spring design based on EN 13906-1: spring rate, solid length, stresses, buckling stability and fatigue life. The static check is a conservative simplification of the standard's own method.",
                Keywords = "compression spring, helical spring, spring design, spring rate, coil spring, buckling, EN 13906",
                RelatedModules = new[] { "extension-spring", "torsion-spring", "materials" },
                // NOT verified, and the description says so rather than claiming the
                // standard. Two deviations are documented on the page itself: the static
                // check compares the Wahl-CORRECTED stress against 0,45*Rm, where
                // EN 13906-1 checks the uncorrected stress against about 0,5*Rm (1,53
                // against about 2,01 on the page's own example, i.e. conservative); and
                // Rm is a single value per wire grade rather than EN 10270's
                // diameter-dependent curve, which is NOT conservative for thick wire.
                // Promote this only once the standard's own static method and the
                // EN 10270 Rm table are implemented - both wait on the standards.
                IsVerified = false,
                VerificationStandards = new[] { "EN 13906-1", "DIN 2089" },
                HasVideo = false
            },

            ["extension-spring"] = new ModuleInfo
            {
                Key = "extension-spring",
                Name = "Extension Spring Calculator",
                Route = "/extension-spring",
                Category = "Springs",
                Icon = "🔗",
                Description = "Helical extension spring design with hooks, based on EN 13906-2: spring rate, initial tension, hook bending and shear stresses, deflection and fatigue life.",
                Keywords = "extension spring, tension spring, spring design, spring calculation, spring rate, hook stress",
                RelatedModules = new[] { "compression-spring", "torsion-spring", "materials" },
                // NOT verified: Rm is a single value per wire grade rather than
                // EN 10270's diameter-dependent curve (not conservative for thick
                // wire), and EN 13906-2's own initial-tension band is a practice
                // range here. The results page states the Rm limitation.
                IsVerified = false,
                VerificationStandards = new[] { "EN 13906-2", "DIN 2089" },
                HasVideo = false
            },

            ["torsion-spring"] = new ModuleInfo
            {
                Key = "torsion-spring",
                Name = "Torsion Spring Calculator",
                Route = "/torsion-spring",
                Category = "Springs",
                Icon = "🔄",
                Description = "Helical torsion spring design based on EN 13906-3: torque-angle rate, bending stress, bore and mandrel clearance, and fatigue life.",
                Keywords = "torsion spring, rotational spring, spring torque, angular deflection, bending stress, EN 13906",
                RelatedModules = new[] { "compression-spring", "extension-spring", "materials" },
                // NOT verified: Rm is a single value per wire grade rather than
                // EN 10270's diameter-dependent curve (not conservative for thick
                // wire), and the reduction applied to the allowable stress for an
                // opening load is a practice figure, not EN 13906-3's own. The
                // results page states the Rm limitation.
                IsVerified = false,
                VerificationStandards = new[] { "EN 13906-3", "DIN 2089" },
                HasVideo = false
            },

            ["disc-spring"] = new ModuleInfo
            {
                Key = "disc-spring",
                Name = "Disc Spring Calculator",
                Route = "/disc-spring",
                Category = "Springs",
                Icon = "🔵",
                Description = "Design disc springs (Belleville washers) and disc spring stacks according to DIN 2092, with the thickness groups and dimension series of DIN 2093. Force-deflection characteristic, the four corner stresses, the snap-through limit and stack geometry.",
                Keywords = "disc spring, Belleville washer, Tellerfeder, conical spring washer, DIN 2092, DIN 2093, disc spring stack, spring characteristic, snap through, Almen Laszlo",
                RelatedModules = new[] { "compression-spring", "extension-spring", "torsion-spring" },
                // NOT verified. The DIN 2092 equation chain is implemented and each part
                // of it is anchored in Tests/DiscSpringTests.cs by an identity rather than
                // by a golden value - K4 = 1 exactly at t' = t for any l0/t, the rate as
                // the derivative of the force, the energy as its integral, the exact
                // sigma_III - sigma_IV = (sigma_II - sigma_I)/delta that follows from the
                // Almen-Laszlo -z/r stress field, and a tangent rate of exactly zero at
                // K4.h0/t' = sqrt(2). What is missing before this can be promoted:
                //  - no reference report or catalogue row has been diffed against it.
                //  - sigma_OM, DIN 2092's reference stress at the cross-section centre, is
                //    NOT implemented: its location could not be reconstructed from the
                //    corner formulas, and a number nobody can check does not belong next
                //    to ones that are anchored.
                //  - the 2600 MPa static figure is applied to |sigma_I| at the flat
                //    position. That is the attribution in common use, but whether DIN 2093
                //    states it for sigma_I or for sigma_OM needs the standard's own words.
                //  - the DIN 2093 fatigue diagrams are not digitised, so sigma_O,zul is an
                //    input and the results say where it has to come from.
                //  - the DIN 2093 size tables are not embedded (see CLAUDE.md on quoting
                //    standards); dimensions are entered freely and the series shown is a
                //    resemblance test on h0/t'.
                // Friction, setting/relaxation and temperature are out of scope and the
                // results card says so.
                IsVerified = false,
                VerificationStandards = new[] { "DIN 2092", "DIN 2093" },
                HasVideo = false
            },

            // ========== GEARS ==========

            ["gear-pair"] = new ModuleInfo
            {
                Key = "gear-pair",
                Name = "Cylindrical Gear Pair Calculator",
                Route = "/gear-pair",
                Category = "Gears",
                Icon = "⚙️",
                Description = "Design spur and helical gear pairs. Calculate geometry, tooth thickness and inspection dimensions, flank tolerances, backlash, bending and contact stress, and safety factors according to ISO 6336, ISO 21771 and ISO 1328-1.",
                Keywords = "spur gear, helical gear, gear design, gear calculation, ISO 6336, ISO 21771, ISO 1328, DIN 3990, gear strength, backlash, base tangent length, span measurement, measurement over pins, tooth thickness, gear tolerances",
                RelatedModules = new[] { "internal-gear", "materials", "ball-bearing", "key-connection" },
                // Verified: KV (6336-1 cl.6 Method B), KHβ/KFβ (cl.7.5/7.6), KHα/KFα (cl.8),
                // YF/YS (6336-3 Method B), ZB/ZD and ZL/Zv/ZR (6336-2 cl.6/12), YNT/ZNT,
                // YδrelT, YRrelT, YX, ZX, ZW, and σFlim/σHlim from 6336-5 Table 1 are all
                // the standards' own equations, checked against their published anchor
                // points; geometry and W_k cross-check against classical table values.
                // f_sh follows the standard's own approximate method (Eq. 57 + Figure 13)
                // from four shaft dimensions; it is not a shaft analysis, and the results
                // say so whenever a representative shaft had to be assumed.
                // Scuffing (ISO/TR 13989-1 flash and -2 integral temperature) and micropitting
                // (ISO/TR 15144-1 Method B) were added in Aug 2026 and are no longer out of
                // scope. Still OUT OF SCOPE, and stated in the results: tooth flank fracture
                // (ISO/TS 6336-4) and planetary arrangements. Internal pairs have their own
                // module, internal-gear (Oct 2026), on the same engine with InternalGear set.
                //
                // BENCHMARKED, Aug 2026, against three KISSsoft 03/2017-03/2018 reports - two
                // generated with ISO 6336:2006 Method B and one (Tutorial 8) with DIN 3990:1987
                // Method B whose Figure 19 prints the ISO result. Roughly 120 quantities were
                // diffed per case. Geometry, kinematics, forces, tooth thickness, W_k, M_d and
                // the DIN 3967 allowances match to under 0,05 %; the strength chain lands
                // within 1 % of the ISO references once they are fed their own ISO 1328-1:1995
                // deviations. Twelve calculation errors were found and fixed in the process -
                // Z_beta, Z_NT, f_ma, x_E, C_B, K_Bgamma, X_R and the rest are recorded in
                // CLAUDE.md with the anchor that caught each one.
                //
                // The one systematic difference left is the flank tolerance edition: this
                // module uses ISO 1328-1:2013, the references were run on the 1995 edition,
                // and that shows up as S_H ~4 % and S_F ~8 % low on one of the three. It is
                // conservative and it is surfaced in the UI.
                IsVerified = true,
                VerificationStandards = new[] { "ISO 6336-1", "ISO 6336-2", "ISO 6336-3", "ISO 6336-5", "ISO 1328-1", "ISO 21771", "ISO/TR 10064-2", "ISO/TR 13989-1", "ISO/TR 13989-2", "ISO/TR 15144-1", "DIN 3967", "ISO 286" },
                HasVideo = false
            },

            ["internal-gear"] = new ModuleInfo
            {
                Key = "internal-gear",
                Name = "Internal Gear Pair Calculator",
                Route = "/internal-gear",
                Category = "Gears",
                Icon = "⚙️",
                Description = "Design an external spur or helical pinion meshing with an internal gear (annulus, ring gear). Geometry, interference checks, dimension between balls, backlash, bending and contact stress, scuffing and micropitting per ISO 6336, ISO 21771, ISO/TR 13989 and ISO/TR 15144.",
                Keywords = "internal gear, ring gear, annulus, internal gear pair, internal spur gear, tip interference, trochoid interference, dimension between balls, ISO 6336, ISO 21771, gear strength, ring gear rim thickness",
                RelatedModules = new[] { "gear-pair", "materials", "ball-bearing" },
                // NOT verified. The internal pair runs the same chain as gear-pair with the
                // internal branches of each standard, but no reference report for an internal
                // pair has been run yet. What it rests on, until one is:
                //  - ISO 6336-3 internal tooth form (60° tangent, Eq. 16/19) checked against an
                //    independent vector derivation, but Eq. (11), the substitute root radius
                //    ρ_fPv, is not implemented - ρ_fP is used as entered.
                //  - K_V: zn2 taken as infinite in Eq. (82) and the annulus as infinite mass in
                //    Eq. (30). Both are assumptions from memory of the standard, not from its text.
                //  - Z_D held at 1; the internal X_G of ISO/TR 13989-1 derived from Eq. (A.6)
                //    with u negative and cross-checked against the general Eq. (5).
                //  - Tip interference by the Colbourne condition, checked against a brute-force
                //    mesh simulation (38 of 38 pairs agree, shifted ones included).
                //  - Root interference d_Nf >= d_Ff with rack-generated form circles; for a
                //    shaper-cut annulus d_Ff2 is an estimate.
                //  - The annulus tip diameter follows from x2 and k only; there is no direct d_a2
                //    input yet, which is how real designs avoid root interference.
                // Promote it once a KISSsoft (or similar) internal-pair report has been diffed
                // the way the three external ones were.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 6336-1", "ISO 6336-2", "ISO 6336-3", "ISO 6336-5", "ISO 1328-1", "ISO 21771", "ISO/TR 10064-2", "ISO/TR 13989-1", "ISO/TR 13989-2", "ISO/TR 15144-1", "DIN 3967", "ISO 286" },
                HasVideo = false
            },

            // ========== SECTION PROPERTIES ==========

            ["shaft"] = new ModuleInfo
            {
                Key = "shaft",
                Name = "Stepped Shaft Calculator",
                Route = "/shaft",
                Category = "Shafts",
                Icon = "📏",
                Description = "Free stepped shaft calculator for a shaft on two or three bearings with spur, helical and bevel gears, belt pulleys and couplings. Bearing reactions, bending moment and torque diagrams, deflection, slope at the bearings, critical speed, and the static and fatigue safety factor of every shoulder, keyway and groove, based on Shigley's method.",
                Keywords = "shaft calculator, shaft design, stepped shaft, gear forces on shaft, bevel gear forces, belt pulley shaft load, shaft deflection, critical speed, fatigue strength, stress concentration, shoulder fillet, keyway, bearing reaction, three bearing shaft, bending moment diagram, Goodman, Shigley",
                RelatedModules = new[] { "key-connection", "ball-bearing", "gear-pair" },
                // Not verified against an outside report. Tests/ShaftTests.cs reproduces the
                // worked examples of Shigley's Chapter 7 that a drawing allows to rebuild:
                // reactions and moments of 7-2, deflections and slopes of 7-3 (within 1 %), the
                // criteria of 7-1 and the bracket Dunkerley-Rayleigh of 7-5. What stays a model:
                // the endurance limit from tensile strength, the fillet factors as fits to
                // Peterson's charts (torsion carried on past h/r = 4), and point bearings, rigid or
                // with one linear stiffness.
                // Shear deflection is in, checked against closed forms and a direct integration. It is deliberately not DIN 743: Parts 2 and 3, with the
                // notch factors and the material data, were not to hand.
                IsVerified = false,
                VerificationStandards = new[] { "Shigley's Mechanical Engineering Design" },
                HasVideo = false
            },

            ["moment-of-inertia"] = new ModuleInfo
            {
                Key = "moment-of-inertia",
                Name = "Moment of Inertia Calculator",
                Route = "/moment-of-inertia",
                Category = "Section Properties",
                Icon = "📊",
                Description = "Calculate section properties for various cross-sectional shapes. Determine moment of inertia, section modulus, radius of gyration, and centroid location.",
                Keywords = "moment of inertia, section modulus, radius of gyration, section properties, cross section, beam design",
                RelatedModules = new[] { "materials", "gear-pair", "compression-spring" },
                IsVerified = true,
                VerificationStandards = new[] { "Reference" },
                HasVideo = false
            },

            // ========== REFERENCE / UTILITY ==========

            ["materials"] = new ModuleInfo
            {
                Key = "materials",
                Name = "Material Database",
                Route = "/materials",
                Category = "Reference",
                Icon = "📋",
                Description = "Comprehensive engineering materials database with mechanical properties, thermal characteristics, and friction coefficients. Steels, aluminum alloys, and spring materials.",
                Keywords = "material database, material properties, steel grades, aluminum alloys, elastic modulus, yield strength",
                RelatedModules = new[] { "compression-spring", "extension-spring", "torsion-spring" },
                IsVerified = true,
                VerificationStandards = new[] { "EN 10027", "ASTM", "DIN" },
                HasVideo = false
            },

            // ========== INFORMATION PAGES ==========

            ["about"] = new ModuleInfo
            {
                Key = "about",
                Name = "About Mekanika",
                Route = "/about",
                Category = "Information",
                Icon = "ℹ️",
                Description = "Learn about Mekanika, our engineering calculation tools, technology stack, and standards used in calculations.",
                Keywords = "about mekanika, engineering tools, online calculators, mechanical engineering, free tools",
                RelatedModules = new[] { "contact", "materials", "bearings" },
                IsVerified = false,
                VerificationStandards = Array.Empty<string>(),
                HasVideo = false
            },

            ["privacy"] = new ModuleInfo
            {
                Key = "privacy",
                Name = "Privacy Policy",
                Route = "/privacy",
                Category = "Information",
                Icon = "🛡️",
                Description = "How Mekanika handles your data: calculations run in your browser, what an optional account stores, and your rights under KVKK and the GDPR.",
                Keywords = "privacy policy, data protection, KVKK, GDPR, client-side calculation, cookies",
                RelatedModules = new[] { "about", "contact" },
                IsVerified = false,
                VerificationStandards = Array.Empty<string>(),
                HasVideo = false
            },

            ["contact"] = new ModuleInfo
            {
                Key = "contact",
                Name = "Contact Us",
                Route = "/contact",
                Category = "Information",
                Icon = "📧",
                Description = "Get in touch with the Mekanika team for questions, feedback, bug reports, or feature requests.",
                Keywords = "contact, feedback, bug report, feature request, support, email",
                RelatedModules = new[] { "about", "materials", "bearings" },
                IsVerified = false,
                VerificationStandards = Array.Empty<string>(),
                HasVideo = false
            }
        };
    }
}

/// <summary>
/// Module information model
/// </summary>
public class ModuleInfo
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Route { get; set; } = "";
    public string Category { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Description { get; set; } = "";
    public string Keywords { get; set; } = "";
    public string[] RelatedModules { get; set; } = Array.Empty<string>();
    public bool IsVerified { get; set; }
    public string[] VerificationStandards { get; set; } = Array.Empty<string>();
    public bool HasVideo { get; set; }
    public string? VideoId { get; set; }
    public string? VideoTitle { get; set; }
}
