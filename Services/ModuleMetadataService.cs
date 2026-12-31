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
                // reference report kept. The finite life above sigma_ASV has a slope of 5 where
                // VDI has 3 (the safe side); thread stripping is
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
                Category = "General",
                Icon = "⭕",
                Description = "Free O-ring groove calculator for piston, rod and face seals, with the limits of ISO 3601-2. Squeeze, stretch, gland fill and extrusion with every tolerance, parts off-centre, cold and hot. Suggests the groove and the AS568 / ISO 3601-1 size.",
                Keywords = "o-ring calculator, o-ring groove calculator, o-ring gland design, o-ring squeeze, o-ring compression, o-ring stretch, gland fill, o-ring size chart, AS568, ISO 3601, extrusion gap, back-up ring, face seal, piston seal, rod seal",
                RelatedModules = new[] { "limits-fits", "tolerance-stack-up", "interference-fit" },
                // Not verified as a whole. Squeeze, stretch, fill and the limits follow ISO 3601-2:2008
                // and reproduce its worked examples (Tests/ORingTests.cs), but newer editions exist
                // and were not to hand. The extrusion limits are read off a published chart and the
                // squeeze force is an estimate from the hardness.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 3601-1", "ISO 3601-2", "AS568", "ISO 286-1" },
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
                Description = "Helical compression spring design based on EN 13906-1: spring rate, solid length, stresses, buckling stability, coil clearance and fatigue strength at 10⁷ cycles.",
                Keywords = "compression spring, helical spring, spring design, spring rate, coil spring, buckling, EN 13906",
                RelatedModules = new[] { "extension-spring", "torsion-spring", "materials" },
                // NOT verified. The static and fatigue checks follow EN 13906-1 since Dec 2026,
                // but Rm follows the wire diameter for SH and DH only (one typical value for
                // every other grade, not conservative for thick wire), the fatigue limits are
                // straight lines fitted to the standard's diagrams, and relaxation is not
                // calculated.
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
                Description = "Helical extension spring design with hooks, based on EN 13906-2: spring rate, initial tension, hook bending and shear stresses, and deflection.",
                Keywords = "extension spring, tension spring, spring design, spring calculation, spring rate, hook stress",
                RelatedModules = new[] { "compression-spring", "torsion-spring", "materials" },
                // NOT verified: Rm follows the wire diameter for SH and DH only, and the hook
                // check is common practice rather than EN 13906-2, which has none. The
                // standard gives no fatigue values, so the page gives none either.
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
                Description = "Helical torsion spring design based on EN 13906-3: torque-angle rate, bending stress, bore and mandrel clearance, and fatigue strength of DH wire.",
                Keywords = "torsion spring, rotational spring, spring torque, angular deflection, bending stress, EN 13906",
                RelatedModules = new[] { "compression-spring", "extension-spring", "materials" },
                // NOT verified: Rm follows the wire diameter for SH and DH only, the fatigue
                // limit is a straight-line fit to the standard's one diagram, and the stress
                // in a leg bend is not calculated.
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
                Description = "Design disc springs (Belleville washers) and disc spring stacks based on DIN 2092, with the groups, series and permissible stresses of DIN 2093. Force-deflection characteristic, stresses, static and fatigue safety, the snap-through limit and stack geometry.",
                Keywords = "disc spring, Belleville washer, Tellerfeder, conical spring washer, DIN 2092, DIN 2093, disc spring stack, spring characteristic, snap through, Almen Laszlo",
                RelatedModules = new[] { "compression-spring", "extension-spring", "torsion-spring" },
                // NOT verified. Forces and stresses agree with the 54 discs of the DIN 2093:2006
                // tables and with SPIROL's design guide; Tests/DiscSpringTests.cs keeps some of
                // those values beside the identities. What is missing:
                //  - DIN 2092 itself, the calculation standard, has not been to hand.
                //  - the fatigue limits are straight-line fits to DIN 2093 Figures 5 to 7, not
                //    the standard's own numbers.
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

            ["spline"] = new ModuleInfo
            {
                Key = "spline",
                Name = "Spline Calculator",
                Route = "/spline",
                Category = "Shaft-Hub Connections",
                Icon = "⚙️",
                Description = "Free spline calculator for splined shafts and hubs under torque: involute splines with the geometry of DIN 5480, straight-sided splines, and involute splines from your own diameters. Flank pressure, shear of the teeth, torsion of the shaft, stress in the hub, torque cycles by AGMA 945, largest torque and required length.",
                Keywords = "spline calculator, splined shaft, involute spline, DIN 5480, straight sided spline, ISO 14, spline strength, spline torque capacity, flank pressure, shaft hub connection, spline length, spline fatigue, torque cycles, AGMA 945, ISO 4156, ANSI B92.1",
                RelatedModules = new[] { "key-connection", "interference-fit", "shaft" },
                // Not verified against an outside report. The geometry follows the relations of
                // DIN 5480-1 as a published draft prints them; the tool addenda of DIN 5480-16 and the
                // end of the shift range agree. The strength is the mean flank pressure of teaching
                // texts with a load share k, not DIN 5466, which was not to hand, and the limit of
                // 0.9 R_e is practice. Torque cycles follow AGMA 945-A18, Clause 10, for a fixed hub;
                // its other half, wear of a hub that rocks, is not used.
                IsVerified = false,
                VerificationStandards = new[] { "DIN 5480", "AGMA 945" },
                HasVideo = false
            },
            ["bolt-circle"] = new ModuleInfo
            {
                Key = "bolt-circle",
                Name = "Bolt Circle Calculator",
                Route = "/bolt-circle",
                Category = "Fasteners",
                Icon = "🔩",
                Description = "Free bolt circle calculator for a flange under torque, transverse force, axial force and bending moment. Load on every bolt, clamp force against slipping and opening, tightening torque, bolt stress, fatigue and surface pressure, and the smallest bolt size that holds, based on VDI 2230.",
                Keywords = "bolt circle calculator, bolt group, bolt pattern, flange bolts, flange coupling, bolt load distribution, bolted flange, pitch circle diameter, eccentric load, friction joint, slip, preload, tightening torque, VDI 2230",
                RelatedModules = new[] { "single-bolt", "boltdatabase", "shaft" },
                // Not verified against an outside report for a whole flange.
                // Tests/BoltCircleTests.cs reproduces Example B2 of VDI 2230-1:2003, which is
                // one bolt of such a flange under torque; the spread of the loads is checked
                // by equilibrium. The flanges are taken as rigid: prying and bolt bending need
                // Part 2 of VDI 2230, which was not to hand.
                IsVerified = false,
                VerificationStandards = new[] { "VDI 2230" },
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
                //    independent vector derivation and against the text, but Eq. (11), the substitute root
                //    radius ρ_fPv, is not implemented: it needs the pinion cutter. It only ever adds to
                //    ρ_fP, so leaving it out rates the annulus root on the safe side.
                //  - K_V: zn2 taken as infinite in Eq. (82), as ISO 6336-1 9.3.1.5 b) says. The annulus as
                //    infinite mass in Eq. (30) is what 6.4.7.4 a) says for a ring fixed to the housing; for a ring
                //    that turns it is an assumption.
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
            ["gear-train"] = new ModuleInfo
            {
                Key = "gear-train",
                Name = "Three-Gear Train Calculator",
                Route = "/gear-train",
                Category = "Gears",
                Icon = "⚙️",
                Description = "Free calculator for a train of three gears: pinion, idler gear and wheel. Geometry and profile shift from both centre distances, tooth root and flank strength by ISO 6336, reversed bending of the idler, forces on all three shafts for any angle between them, and the room between the outer gears.",
                Keywords = "idler gear calculator, three gear train, gear train calculator, idler gear, reversed bending, ISO 6336, idler shaft force, gear strength, intermediate gear, gear ratio calculator, spur gear train, helical gear train",
                RelatedModules = new[] { "gear-pair", "internal-gear", "shaft" },
                // Each mesh runs through the gear pair engine, which was compared with four reports.
                // What a train adds was not compared with one: the idler's factor (ISO 6336-5 5.3.3,
                // ISO 6336-3 Annex B), the resonance of three masses (ISO 6336-1 6.4.7.5) and the
                // shaft forces rest on closed forms and balances in GearTrainTests.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 6336" },
                HasVideo = false
            },

            ["planetary-gear"] = new ModuleInfo
            {
                Key = "planetary-gear",
                Name = "Planetary Gear Calculator",
                Route = "/planetary-gear",
                Category = "Gears",
                Icon = "⚙️",
                Description = "Free planetary gear calculator (epicyclic gear). Ratio, speeds, torques and efficiency with ring, sun or carrier fixed, whether the planets can be assembled, load sharing, tooth root and flank strength of sun, planets and ring by ISO 6336, and the force on the planet pins.",
                Keywords = "planetary gear calculator, epicyclic gear, planetary gear ratio, Willis equation, sun gear, ring gear, planet carrier, planetary gearbox design, load sharing factor, ISO 6336, assembly condition, planet bearing force",
                RelatedModules = new[] { "internal-gear", "gear-pair", "gear-train" },
                // Each mesh runs through the gear pair engine. The internal one was never compared with a
                // report, and nothing that a planetary gear adds was: load sharing (a range from the
                // literature), resonance (ISO 6336-1 6.4.7.4, by its own words a first estimate) and the
                // forces on the pins. Speeds, torques and load cycles rest on closed forms in PlanetaryGearTests.
                IsVerified = false,
                VerificationStandards = new[] { "ISO 6336" },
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
                Description = "Free stepped shaft calculator for a shaft on two or three bearings with spur, helical and bevel gears, belt pulleys and couplings. Bearing reactions, bending moment and torque diagrams, deflection, slope at the bearings, critical speed, and the static and fatigue safety factor of every shoulder, keyway, groove and cross hole, based on Shigley's method.",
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
                Category = "General",
                Icon = "📊",
                Description = "Calculate section properties for various cross-sectional shapes. Determine moment of inertia, section modulus, radius of gyration, and centroid location.",
                Keywords = "moment of inertia, section modulus, radius of gyration, section properties, cross section, beam design",
                RelatedModules = new[] { "materials", "gear-pair", "compression-spring" },
                IsVerified = true,
                VerificationStandards = new[] { "Reference" },
                HasVideo = false
            },

            ["buckling"] = new ModuleInfo
            {
                Key = "buckling",
                Name = "Column Buckling Calculator",
                Route = "/buckling",
                Category = "General",
                Icon = "📊",
                Description = "Free column buckling calculator. Critical load of bars, tubes and profiles by Euler and Johnson, for different ends in the two directions, with the load in the middle or beside it (secant formula). Largest load, largest length and the size of section needed.",
                Keywords = "buckling calculator, column buckling, Euler buckling, Johnson formula, critical load, slenderness ratio, secant formula, eccentric load, effective length, strut calculator, tube buckling, end conditions",
                RelatedModules = new[] { "moment-of-inertia", "materials", "shaft" },
                // Two published worked examples are reproduced and the formulas agree with an integrated
                // bar (BucklingTests). Not compared with a report: walls that buckle on their own. Twisting
                // of open sections is not calculated at all.
                IsVerified = false,
                VerificationStandards = new[] { "Shigley's Mechanical Engineering Design" },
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
