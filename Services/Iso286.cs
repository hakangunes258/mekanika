using System;
using System.Collections.Generic;
using System.Globalization;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// ISO 286-1:2010, the ISO code system for tolerances on linear sizes: the standard
/// tolerance grades (Table 1), the fundamental deviations for holes and shafts (Tables 2 to
/// 5), the delta values (Table 3, right-hand columns), and the reading rules of 4.3 that turn
/// a nominal size and a tolerance class such as "H7" or "zc10" into its two limit deviations.
///
/// Coverage is the whole standard: nominal sizes above 0 up to and including 3150 mm, grades
/// IT01, IT0 and IT1 to IT18, and every fundamental deviation identifier, a to zc and A to ZC.
/// Where the standard leaves a cell empty the class is not defined, and this class says so
/// rather than inventing a value.
///
/// All deviations are in micrometres. Sign convention (ISO 286-1, 4.1): + above the nominal
/// size, - below it.
///
/// How the tables got here. They were extracted from the PDF by word coordinates rather than
/// typed, and then cross-checked three ways before this file was generated from them:
///
///   1. They reproduce every value this class carried before (IT5..IT11 and shafts n..u up to
///      500 mm, 241 values) exactly.
///   2. The hole tables are the mirror of the shaft tables: A..H = -(a..h), P..ZC = -(p..zc),
///      and the fixed part of K, M and N = -(k, m, n). 1107 such pairs were compared.
///   3. The "+ delta" marks in the K, M and N columns sit exactly where 4.3.2.5 says delta
///      applies (above 3 up to 500 mm), and nowhere else.
///
/// Check 2 found one disagreement, and it is resolved here rather than copied: for shaft "ef"
/// above 18 up to 30 mm, Table 4 prints -25 while Table 2 prints EF +28. The intermediate
/// letters cd, ef and fg lie close to the geometric mean of their neighbours (not exactly: the
/// printed values are rounded, e.g. cd 34 against 34.6 and 70 against 68.9), and
/// sqrt(e * f) = sqrt(40 * 20) = 28.3 there. In every other range the two tables agree. So -28
/// is used and Iso286Tests pins it; ISO 286-2 or a corrigendum has not been seen.
///
/// Do not edit the tables by hand. They are generated; see the note in CLAUDE.md.
/// </summary>
public static class Iso286
{
    /// <summary>Largest nominal size the standard covers, in mm.</summary>
    public const double MaxNominalSize = 3150;

    private const double N = double.NaN;

    // Upper bounds (inclusive) of the 21 main size ranges of Table 1. A range is
    // "above the previous bound up to and including this one"; the first starts above 0.
    private static readonly double[] MainRanges =
        { 3, 6, 10, 18, 30, 50, 80, 120, 180, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150 };

    // Upper bounds of the 41 ranges Tables 2 to 5 are printed against. Most columns repeat
    // one value across the subdivisions of a main range; a to c, r to zc (and A to C, R to ZC)
    // genuinely differ between them (ISO 286-1, 4.1, Note 4).
    private static readonly double[] SubRanges =
        { 3, 6, 10, 14, 18, 24, 30, 40, 50, 65, 80, 100, 120, 140, 160, 180, 200, 225, 250, 280, 315,
          355, 400, 450, 500, 560, 630, 710, 800, 900, 1000, 1120, 1250, 1400, 1600, 1800, 2000,
          2240, 2500, 2800, 3150 };

    // ---- Table 1: standard tolerance values, in micrometres ------------------------
    // Rows IT01, IT0, IT1 .. IT18; columns against MainRanges. IT12..IT18 are printed
    // in millimetres in the standard and are held here in micrometres like the rest.
    private static readonly Dictionary<string, double[]> ItTable = new()
    {
        ["IT01"] = new double[] {   0.3,   0.4,   0.4,   0.5,   0.6,   0.6,   0.8,     1,   1.2,     2,   2.5,     3,     4,     N,     N,     N,     N,     N,     N,     N,     N },
        ["IT0"] = new double[] {   0.5,   0.6,   0.6,   0.8,     1,     1,   1.2,   1.5,     2,     3,     4,     5,     6,     N,     N,     N,     N,     N,     N,     N,     N },
        ["IT1"] = new double[] {   0.8,     1,     1,   1.2,   1.5,   1.5,     2,   2.5,   3.5,   4.5,     6,     7,     8,     9,    10,    11,    13,    15,    18,    22,    26 },
        ["IT2"] = new double[] {   1.2,   1.5,   1.5,     2,   2.5,   2.5,     3,     4,     5,     7,     8,     9,    10,    11,    13,    15,    18,    21,    25,    30,    36 },
        ["IT3"] = new double[] {     2,   2.5,   2.5,     3,     4,     4,     5,     6,     8,    10,    12,    13,    15,    16,    18,    21,    24,    29,    35,    41,    50 },
        ["IT4"] = new double[] {     3,     4,     4,     5,     6,     7,     8,    10,    12,    14,    16,    18,    20,    22,    25,    28,    33,    39,    46,    55,    68 },
        ["IT5"] = new double[] {     4,     5,     6,     8,     9,    11,    13,    15,    18,    20,    23,    25,    27,    32,    36,    40,    47,    55,    65,    78,    96 },
        ["IT6"] = new double[] {     6,     8,     9,    11,    13,    16,    19,    22,    25,    29,    32,    36,    40,    44,    50,    56,    66,    78,    92,   110,   135 },
        ["IT7"] = new double[] {    10,    12,    15,    18,    21,    25,    30,    35,    40,    46,    52,    57,    63,    70,    80,    90,   105,   125,   150,   175,   210 },
        ["IT8"] = new double[] {    14,    18,    22,    27,    33,    39,    46,    54,    63,    72,    81,    89,    97,   110,   125,   140,   165,   195,   230,   280,   330 },
        ["IT9"] = new double[] {    25,    30,    36,    43,    52,    62,    74,    87,   100,   115,   130,   140,   155,   175,   200,   230,   260,   310,   370,   440,   540 },
        ["IT10"] = new double[] {    40,    48,    58,    70,    84,   100,   120,   140,   160,   185,   210,   230,   250,   280,   320,   360,   420,   500,   600,   700,   860 },
        ["IT11"] = new double[] {    60,    75,    90,   110,   130,   160,   190,   220,   250,   290,   320,   360,   400,   440,   500,   560,   660,   780,   920,  1100,  1350 },
        ["IT12"] = new double[] {   100,   120,   150,   180,   210,   250,   300,   350,   400,   460,   520,   570,   630,   700,   800,   900,  1050,  1250,  1500,  1750,  2100 },
        ["IT13"] = new double[] {   140,   180,   220,   270,   330,   390,   460,   540,   630,   720,   810,   890,   970,  1100,  1250,  1400,  1650,  1950,  2300,  2800,  3300 },
        ["IT14"] = new double[] {   250,   300,   360,   430,   520,   620,   740,   870,  1000,  1150,  1300,  1400,  1550,  1750,  2000,  2300,  2600,  3100,  3700,  4400,  5400 },
        ["IT15"] = new double[] {   400,   480,   580,   700,   840,  1000,  1200,  1400,  1600,  1850,  2100,  2300,  2500,  2800,  3200,  3600,  4200,  5000,  6000,  7000,  8600 },
        ["IT16"] = new double[] {   600,   750,   900,  1100,  1300,  1600,  1900,  2200,  2500,  2900,  3200,  3600,  4000,  4400,  5000,  5600,  6600,  7800,  9200, 11000, 13500 },
        ["IT17"] = new double[] {  1000,  1200,  1500,  1800,  2100,  2500,  3000,  3500,  4000,  4600,  5200,  5700,  6300,  7000,  8000,  9000, 10500, 12500, 15000, 17500, 21000 },
        ["IT18"] = new double[] {  1400,  1800,  2200,  2700,  3300,  3900,  4600,  5400,  6300,  7200,  8100,  8900,  9700, 11000, 12500, 14000, 16500, 19500, 23000, 28000, 33000 },
    };

    // ---- Tables 4 and 5: shaft fundamental deviations, in micrometres (es for a..h, ei for j..zc) ----
    private static readonly Dictionary<string, double[]> ShaftDeviation = new()
    {
        ["a"] = new double[] {  -270,  -270,  -280,  -290,  -290,  -300,  -300,  -310,  -320,  -340,  -360,  -380,  -410,  -460,  -520,  -580,  -660,  -740,  -820,  -920, -1050, -1200, -1350, -1500, -1650,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["b"] = new double[] {  -140,  -140,  -150,  -150,  -150,  -160,  -160,  -170,  -180,  -190,  -200,  -220,  -240,  -260,  -280,  -310,  -340,  -380,  -420,  -480,  -540,  -600,  -680,  -760,  -840,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["c"] = new double[] {   -60,   -70,   -80,   -95,   -95,  -110,  -110,  -120,  -130,  -140,  -150,  -170,  -180,  -200,  -210,  -230,  -240,  -260,  -280,  -300,  -330,  -360,  -400,  -440,  -480,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["cd"] = new double[] {   -34,   -46,   -56,   -70,   -70,   -85,   -85,  -100,  -100,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["d"] = new double[] {   -20,   -30,   -40,   -50,   -50,   -65,   -65,   -80,   -80,  -100,  -100,  -120,  -120,  -145,  -145,  -145,  -170,  -170,  -170,  -190,  -190,  -210,  -210,  -230,  -230,  -260,  -260,  -290,  -290,  -320,  -320,  -350,  -350,  -390,  -390,  -430,  -430,  -480,  -480,  -520,  -520 },
        ["e"] = new double[] {   -14,   -20,   -25,   -32,   -32,   -40,   -40,   -50,   -50,   -60,   -60,   -72,   -72,   -85,   -85,   -85,  -100,  -100,  -100,  -110,  -110,  -125,  -125,  -135,  -135,  -145,  -145,  -160,  -160,  -170,  -170,  -195,  -195,  -220,  -220,  -240,  -240,  -260,  -260,  -290,  -290 },
        ["ef"] = new double[] {   -10,   -14,   -18,   -23,   -23,   -28,   -28,   -35,   -35,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["f"] = new double[] {    -6,   -10,   -13,   -16,   -16,   -20,   -20,   -25,   -25,   -30,   -30,   -36,   -36,   -43,   -43,   -43,   -50,   -50,   -50,   -56,   -56,   -62,   -62,   -68,   -68,   -76,   -76,   -80,   -80,   -86,   -86,   -98,   -98,  -110,  -110,  -120,  -120,  -130,  -130,  -145,  -145 },
        ["fg"] = new double[] {    -4,    -6,    -8,   -10,   -10,   -12,   -12,   -15,   -15,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["g"] = new double[] {    -2,    -4,    -5,    -6,    -6,    -7,    -7,    -9,    -9,   -10,   -10,   -12,   -12,   -14,   -14,   -14,   -15,   -15,   -15,   -17,   -17,   -18,   -18,   -20,   -20,   -22,   -22,   -24,   -24,   -26,   -26,   -28,   -28,   -30,   -30,   -32,   -32,   -34,   -34,   -38,   -38 },
        ["h"] = new double[] {     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0 },
        ["j5_6"] = new double[] {    -2,    -2,    -2,    -3,    -3,    -4,    -4,    -5,    -5,    -7,    -7,    -9,    -9,   -11,   -11,   -11,   -13,   -13,   -13,   -16,   -16,   -18,   -18,   -20,   -20,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["j7"] = new double[] {    -4,    -4,    -5,    -6,    -6,    -8,    -8,   -10,   -10,   -12,   -12,   -15,   -15,   -18,   -18,   -18,   -21,   -21,   -21,   -26,   -26,   -28,   -28,   -32,   -32,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["j8"] = new double[] {    -6,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["k4_7"] = new double[] {     0,     1,     1,     1,     1,     2,     2,     2,     2,     2,     2,     3,     3,     3,     3,     3,     4,     4,     4,     4,     4,     4,     4,     5,     5,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0 },
        ["k_other"] = new double[] {     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0 },
        ["m"] = new double[] {     2,     4,     6,     7,     7,     8,     8,     9,     9,    11,    11,    13,    13,    15,    15,    15,    17,    17,    17,    20,    20,    21,    21,    23,    23,    26,    26,    30,    30,    34,    34,    40,    40,    48,    48,    58,    58,    68,    68,    76,    76 },
        ["n"] = new double[] {     4,     8,    10,    12,    12,    15,    15,    17,    17,    20,    20,    23,    23,    27,    27,    27,    31,    31,    31,    34,    34,    37,    37,    40,    40,    44,    44,    50,    50,    56,    56,    66,    66,    78,    78,    92,    92,   110,   110,   135,   135 },
        ["p"] = new double[] {     6,    12,    15,    18,    18,    22,    22,    26,    26,    32,    32,    37,    37,    43,    43,    43,    50,    50,    50,    56,    56,    62,    62,    68,    68,    78,    78,    88,    88,   100,   100,   120,   120,   140,   140,   170,   170,   195,   195,   240,   240 },
        ["r"] = new double[] {    10,    15,    19,    23,    23,    28,    28,    34,    34,    41,    43,    51,    54,    63,    65,    68,    77,    80,    84,    94,    98,   108,   114,   126,   132,   150,   155,   175,   185,   210,   220,   250,   260,   300,   330,   370,   400,   440,   460,   550,   580 },
        ["s"] = new double[] {    14,    19,    23,    28,    28,    35,    35,    43,    43,    53,    59,    71,    79,    92,   100,   108,   122,   130,   140,   158,   170,   190,   208,   232,   252,   280,   310,   340,   380,   430,   470,   520,   580,   640,   720,   820,   920,  1000,  1100,  1250,  1400 },
        ["t"] = new double[] {     N,     N,     N,     N,     N,     N,    41,    48,    54,    66,    75,    91,   104,   122,   134,   146,   166,   180,   196,   218,   240,   268,   294,   330,   360,   400,   450,   500,   560,   620,   680,   780,   840,   960,  1050,  1200,  1350,  1500,  1650,  1900,  2100 },
        ["u"] = new double[] {    18,    23,    28,    33,    33,    41,    48,    60,    70,    87,   102,   124,   144,   170,   190,   210,   236,   258,   284,   315,   350,   390,   435,   490,   540,   600,   660,   740,   840,   940,  1050,  1150,  1300,  1450,  1600,  1850,  2000,  2300,  2500,  2900,  3200 },
        ["v"] = new double[] {     N,     N,     N,     N,    39,    47,    55,    68,    81,   102,   120,   146,   172,   202,   228,   252,   284,   310,   340,   385,   425,   475,   530,   595,   660,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["x"] = new double[] {    20,    28,    34,    40,    45,    54,    64,    80,    97,   122,   146,   178,   210,   248,   280,   310,   350,   385,   425,   475,   525,   590,   660,   740,   820,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["y"] = new double[] {     N,     N,     N,     N,     N,    63,    75,    94,   114,   144,   174,   214,   254,   300,   340,   380,   425,   470,   520,   580,   650,   730,   820,   920,  1000,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["z"] = new double[] {    26,    35,    42,    50,    60,    73,    88,   112,   136,   172,   210,   258,   310,   365,   415,   465,   520,   575,   640,   710,   790,   900,  1000,  1100,  1250,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["za"] = new double[] {    32,    42,    52,    64,    77,    98,   118,   148,   180,   226,   274,   335,   400,   470,   535,   600,   670,   740,   820,   920,  1000,  1150,  1300,  1450,  1600,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["zb"] = new double[] {    40,    50,    67,    90,   108,   136,   160,   200,   242,   300,   360,   445,   525,   620,   700,   780,   880,   960,  1050,  1200,  1300,  1500,  1650,  1850,  2100,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["zc"] = new double[] {    60,    80,    97,   130,   150,   188,   218,   274,   325,   405,   480,   585,   690,   800,   900,  1000,  1150,  1250,  1350,  1550,  1700,  1900,  2100,  2400,  2600,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
    };

    // ---- Tables 2 and 3: hole fundamental deviations, in micrometres (EI for A..H, ES for J..ZC) ----
    private static readonly Dictionary<string, double[]> HoleDeviation = new()
    {
        ["A"] = new double[] {   270,   270,   280,   290,   290,   300,   300,   310,   320,   340,   360,   380,   410,   460,   520,   580,   660,   740,   820,   920,  1050,  1200,  1350,  1500,  1650,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["B"] = new double[] {   140,   140,   150,   150,   150,   160,   160,   170,   180,   190,   200,   220,   240,   260,   280,   310,   340,   380,   420,   480,   540,   600,   680,   760,   840,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["C"] = new double[] {    60,    70,    80,    95,    95,   110,   110,   120,   130,   140,   150,   170,   180,   200,   210,   230,   240,   260,   280,   300,   330,   360,   400,   440,   480,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["CD"] = new double[] {    34,    46,    56,    70,    70,    85,    85,   100,   100,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["D"] = new double[] {    20,    30,    40,    50,    50,    65,    65,    80,    80,   100,   100,   120,   120,   145,   145,   145,   170,   170,   170,   190,   190,   210,   210,   230,   230,   260,   260,   290,   290,   320,   320,   350,   350,   390,   390,   430,   430,   480,   480,   520,   520 },
        ["E"] = new double[] {    14,    20,    25,    32,    32,    40,    40,    50,    50,    60,    60,    72,    72,    85,    85,    85,   100,   100,   100,   110,   110,   125,   125,   135,   135,   145,   145,   160,   160,   170,   170,   195,   195,   220,   220,   240,   240,   260,   260,   290,   290 },
        ["EF"] = new double[] {    10,    14,    18,    23,    23,    28,    28,    35,    35,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["F"] = new double[] {     6,    10,    13,    16,    16,    20,    20,    25,    25,    30,    30,    36,    36,    43,    43,    43,    50,    50,    50,    56,    56,    62,    62,    68,    68,    76,    76,    80,    80,    86,    86,    98,    98,   110,   110,   120,   120,   130,   130,   145,   145 },
        ["FG"] = new double[] {     4,     6,     8,    10,    10,    12,    12,    15,    15,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["G"] = new double[] {     2,     4,     5,     6,     6,     7,     7,     9,     9,    10,    10,    12,    12,    14,    14,    14,    15,    15,    15,    17,    17,    18,    18,    20,    20,    22,    22,    24,    24,    26,    26,    28,    28,    30,    30,    32,    32,    34,    34,    38,    38 },
        ["H"] = new double[] {     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0 },
        ["J6"] = new double[] {     2,     5,     5,     6,     6,     8,     8,    10,    10,    13,    13,    16,    16,    18,    18,    18,    22,    22,    22,    25,    25,    29,    29,    33,    33,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["J7"] = new double[] {     4,     6,     8,    10,    10,    12,    12,    14,    14,    18,    18,    22,    22,    26,    26,    26,    30,    30,    30,    36,    36,    39,    39,    43,    43,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["J8"] = new double[] {     6,    10,    12,    15,    15,    20,    20,    24,    24,    28,    28,    34,    34,    41,    41,    41,    47,    47,    47,    55,    55,    60,    60,    66,    66,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["K_le8"] = new double[] {     0,    -1,    -1,    -1,    -1,    -2,    -2,    -2,    -2,    -2,    -2,    -3,    -3,    -3,    -3,    -3,    -4,    -4,    -4,    -4,    -4,    -4,    -4,    -5,    -5,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0 },
        ["K_gt8"] = new double[] {     0,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["M_le8"] = new double[] {    -2,    -4,    -6,    -7,    -7,    -8,    -8,    -9,    -9,   -11,   -11,   -13,   -13,   -15,   -15,   -15,   -17,   -17,   -17,   -20,   -20,   -21,   -21,   -23,   -23,   -26,   -26,   -30,   -30,   -34,   -34,   -40,   -40,   -48,   -48,   -58,   -58,   -68,   -68,   -76,   -76 },
        ["M_gt8"] = new double[] {    -2,    -4,    -6,    -7,    -7,    -8,    -8,    -9,    -9,   -11,   -11,   -13,   -13,   -15,   -15,   -15,   -17,   -17,   -17,   -20,   -20,   -21,   -21,   -23,   -23,   -26,   -26,   -30,   -30,   -34,   -34,   -40,   -40,   -48,   -48,   -58,   -58,   -68,   -68,   -76,   -76 },
        ["N_le8"] = new double[] {    -4,    -8,   -10,   -12,   -12,   -15,   -15,   -17,   -17,   -20,   -20,   -23,   -23,   -27,   -27,   -27,   -31,   -31,   -31,   -34,   -34,   -37,   -37,   -40,   -40,   -44,   -44,   -50,   -50,   -56,   -56,   -66,   -66,   -78,   -78,   -92,   -92,  -110,  -110,  -135,  -135 },
        ["N_gt8"] = new double[] {    -4,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     0,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["P"] = new double[] {    -6,   -12,   -15,   -18,   -18,   -22,   -22,   -26,   -26,   -32,   -32,   -37,   -37,   -43,   -43,   -43,   -50,   -50,   -50,   -56,   -56,   -62,   -62,   -68,   -68,   -78,   -78,   -88,   -88,  -100,  -100,  -120,  -120,  -140,  -140,  -170,  -170,  -195,  -195,  -240,  -240 },
        ["R"] = new double[] {   -10,   -15,   -19,   -23,   -23,   -28,   -28,   -34,   -34,   -41,   -43,   -51,   -54,   -63,   -65,   -68,   -77,   -80,   -84,   -94,   -98,  -108,  -114,  -126,  -132,  -150,  -155,  -175,  -185,  -210,  -220,  -250,  -260,  -300,  -330,  -370,  -400,  -440,  -460,  -550,  -580 },
        ["S"] = new double[] {   -14,   -19,   -23,   -28,   -28,   -35,   -35,   -43,   -43,   -53,   -59,   -71,   -79,   -92,  -100,  -108,  -122,  -130,  -140,  -158,  -170,  -190,  -208,  -232,  -252,  -280,  -310,  -340,  -380,  -430,  -470,  -520,  -580,  -640,  -720,  -820,  -920, -1000, -1100, -1250, -1400 },
        ["T"] = new double[] {     N,     N,     N,     N,     N,     N,   -41,   -48,   -54,   -66,   -75,   -91,  -104,  -122,  -134,  -146,  -166,  -180,  -196,  -218,  -240,  -268,  -294,  -330,  -360,  -400,  -450,  -500,  -560,  -620,  -680,  -780,  -840,  -960, -1050, -1200, -1350, -1500, -1650, -1900, -2100 },
        ["U"] = new double[] {   -18,   -23,   -28,   -33,   -33,   -41,   -48,   -60,   -70,   -87,  -102,  -124,  -144,  -170,  -190,  -210,  -236,  -258,  -284,  -315,  -350,  -390,  -435,  -490,  -540,  -600,  -660,  -740,  -840,  -940, -1050, -1150, -1300, -1450, -1600, -1850, -2000, -2300, -2500, -2900, -3200 },
        ["V"] = new double[] {     N,     N,     N,     N,   -39,   -47,   -55,   -68,   -81,  -102,  -120,  -146,  -172,  -202,  -228,  -252,  -284,  -310,  -340,  -385,  -425,  -475,  -530,  -595,  -660,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["X"] = new double[] {   -20,   -28,   -34,   -40,   -45,   -54,   -64,   -80,   -97,  -122,  -146,  -178,  -210,  -248,  -280,  -310,  -350,  -385,  -425,  -475,  -525,  -590,  -660,  -740,  -820,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["Y"] = new double[] {     N,     N,     N,     N,     N,   -63,   -75,   -94,  -114,  -144,  -174,  -214,  -254,  -300,  -340,  -380,  -425,  -470,  -520,  -580,  -650,  -730,  -820,  -920, -1000,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["Z"] = new double[] {   -26,   -35,   -42,   -50,   -60,   -73,   -88,  -112,  -136,  -172,  -210,  -258,  -310,  -365,  -415,  -465,  -520,  -575,  -640,  -710,  -790,  -900, -1000, -1100, -1250,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["ZA"] = new double[] {   -32,   -42,   -52,   -64,   -77,   -98,  -118,  -148,  -180,  -226,  -274,  -335,  -400,  -470,  -535,  -600,  -670,  -740,  -820,  -920, -1000, -1150, -1300, -1450, -1600,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["ZB"] = new double[] {   -40,   -50,   -67,   -90,  -108,  -136,  -160,  -200,  -242,  -300,  -360,  -445,  -525,  -620,  -700,  -780,  -880,  -960, -1050, -1200, -1300, -1500, -1650, -1850, -2100,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
        ["ZC"] = new double[] {   -60,   -80,   -97,  -130,  -150,  -188,  -218,  -274,  -325,  -405,  -480,  -585,  -690,  -800,  -900, -1000, -1150, -1250, -1350, -1550, -1700, -1900, -2100, -2400, -2600,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N,     N },
    };

    // ---- Table 3, right-hand columns: the delta values, in micrometres -------------
    // Rows IT3 .. IT8; columns against the first 13 MainRanges (up to 500 mm).
    private static readonly double[][] DeltaTable =
    {
        /* IT3 */ new double[] {    0,    1,    1,    1,  1.5,  1.5,    2,    2,    3,    3,    4,    4,    5 },
        /* IT4 */ new double[] {    0,  1.5,  1.5,    2,    2,    3,    3,    4,    4,    4,    4,    5,    5 },
        /* IT5 */ new double[] {    0,    1,    2,    3,    3,    4,    5,    5,    6,    6,    7,    7,    7 },
        /* IT6 */ new double[] {    0,    3,    3,    3,    4,    5,    6,    7,    7,    9,    9,   11,   13 },
        /* IT7 */ new double[] {    0,    4,    6,    7,    8,    9,   11,   13,   15,   17,   20,   21,   23 },
        /* IT8 */ new double[] {    0,    6,    7,    9,   12,   14,   16,   19,   23,   26,   29,   32,   34 },
    };

    // =====================================================================================
    // Size ranges
    // =====================================================================================

    private static int IndexOf(double[] ranges, double size)
    {
        if (!(size > 0) || size > ranges[ranges.Length - 1]) return -1;
        for (int i = 0; i < ranges.Length; i++)
            if (size <= ranges[i]) return i;
        return -1;
    }

    /// <summary>The main size range (Table 1) that contains <paramref name="size"/>, or null.</summary>
    public static (double Above, double UpTo)? MainRangeOf(double size)
    {
        int i = IndexOf(MainRanges, size);
        return i < 0 ? null : (i == 0 ? 0 : MainRanges[i - 1], MainRanges[i]);
    }

    /// <summary>The range Tables 2 to 5 are read against for <paramref name="size"/>, or null.</summary>
    public static (double Above, double UpTo)? SubRangeOf(double size)
    {
        int i = IndexOf(SubRanges, size);
        return i < 0 ? null : (i == 0 ? 0 : SubRanges[i - 1], SubRanges[i]);
    }

    // =====================================================================================
    // Table 1 and the delta values
    // =====================================================================================

    /// <summary>Grade labels in order, as written after the letter: "01", "0", "1" .. "18".</summary>
    public static readonly string[] Grades =
        { "01", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18" };

    /// <summary>
    /// Standard tolerance value ITn in micrometres, or null where the standard does not
    /// define it (IT01 and IT0 above 500 mm, or a size outside 0 &lt; D &lt;= 3150 mm).
    /// </summary>
    /// <param name="grade">"01", "0", or "1" to "18".</param>
    public static double? GetStandardTolerance(string grade, double size)
    {
        if (!ItTable.TryGetValue("IT" + grade, out var row)) return null;
        int i = IndexOf(MainRanges, size);
        if (i < 0 || double.IsNaN(row[i])) return null;
        return row[i];
    }

    /// <summary>Delta for grades IT3..IT8 above 3 up to 500 mm (Table 3); 0 everywhere else.</summary>
    /// <remarks>
    /// "It is only relevant for deviations K to ZC and for standard tolerance grades IT3 to
    /// IT7/IT8" (4.1). The table itself is 0 up to 3 mm and stops at 500 mm, so outside those
    /// bounds the printed fixed value is the whole fundamental deviation.
    /// </remarks>
    public static double Delta(int grade, double size)
    {
        if (grade < 3 || grade > 8) return 0;
        int i = IndexOf(MainRanges, size);
        if (i < 0 || i >= DeltaTable[0].Length) return 0;
        return DeltaTable[grade - 3][i];
    }

    // =====================================================================================
    // Tolerance classes
    // =====================================================================================

    /// <summary>Fundamental deviation identifiers for shafts, in the order of Figure 9.</summary>
    public static readonly string[] ShaftIdentifiers =
        { "a", "b", "c", "cd", "d", "e", "ef", "f", "fg", "g", "h", "js", "j", "k",
          "m", "n", "p", "r", "s", "t", "u", "v", "x", "y", "z", "za", "zb", "zc" };

    /// <summary>Fundamental deviation identifiers for holes, in the order of Figure 8.</summary>
    public static readonly string[] HoleIdentifiers =
        { "A", "B", "C", "CD", "D", "E", "EF", "F", "FG", "G", "H", "JS", "J", "K",
          "M", "N", "P", "R", "S", "T", "U", "V", "X", "Y", "Z", "ZA", "ZB", "ZC" };

    /// <summary>A tolerance class: fundamental deviation identifier plus standard tolerance grade.</summary>
    public sealed record ToleranceClass(string Identifier, string Grade)
    {
        public bool IsHole => char.IsUpper(Identifier[0]);
        public string Code => Identifier + Grade;
        /// <summary>The grade as a number: -1 for IT01, 0 for IT0, otherwise 1..18.</summary>
        public int GradeNumber => Grade == "01" ? -1 : int.Parse(Grade, CultureInfo.InvariantCulture);
        public override string ToString() => Code;
    }

    /// <summary>
    /// Reads a tolerance class written the 4.2 way, e.g. "H7", "g6", "js11", "ZC10", "h01".
    /// The case of the first letter decides hole (upper) or shaft (lower); a two-letter
    /// identifier is matched before a one-letter one, so "zc8" is zc and not z with grade "c8".
    /// </summary>
    public static bool TryParse(string? code, out ToleranceClass cls)
    {
        cls = null!;
        if (string.IsNullOrWhiteSpace(code)) return false;
        code = code.Trim();

        bool hole = char.IsUpper(code[0]);
        var ids = hole ? HoleIdentifiers : ShaftIdentifiers;
        string normalised = hole ? code.ToUpperInvariant() : code.ToLowerInvariant();

        foreach (var len in new[] { 2, 1 })
        {
            if (normalised.Length <= len) continue;
            string id = normalised.Substring(0, len);
            if (Array.IndexOf(ids, id) < 0) continue;
            string grade = normalised.Substring(len);
            if (Array.IndexOf(Grades, grade) < 0) return false;
            cls = new ToleranceClass(id, grade);
            return true;
        }
        return false;
    }

    /// <summary>The two limit deviations of a tolerance class at one nominal size, and how they were found.</summary>
    public sealed record Limits(
        ToleranceClass Class,
        double NominalSize,
        double StandardTolerance,       // IT, um
        double Upper,                   // ES or es, um
        double Lower,                   // EI or ei, um
        double? FundamentalDeviation,   // null for js / JS, which have none (4.1, Note 3)
        bool FundamentalIsUpper,
        double Delta,                   // um added to the printed value; 0 when it does not apply
        string? Note)
    {
        public double UpperSize => NominalSize + Upper / 1000.0;
        public double LowerSize => NominalSize + Lower / 1000.0;
        public double MidSize => NominalSize + (Upper + Lower) / 2000.0;
    }

    /// <summary>
    /// Applies the reading rules of 4.3: Table 1 for the tolerance, Tables 2 to 5 for the
    /// fundamental deviation, delta where 4.3.2.5 calls for it, and Figures 8 and 9 for the
    /// other limit. Returns false with a reason when the class is not defined at that size.
    /// </summary>
    public static bool TryResolve(string? code, double size, out Limits limits, out string error)
    {
        limits = null!;
        if (!TryParse(code, out var cls))
        {
            error = $"\"{code}\" is not an ISO 286 tolerance class. Write the letter(s) and the grade together, e.g. H7, g6, js11.";
            return false;
        }
        return TryResolve(cls, size, out limits, out error);
    }

    public static bool TryResolve(ToleranceClass cls, double size, out Limits limits, out string error)
    {
        limits = null!;
        error = "";

        if (!(size > 0) || size > MaxNominalSize)
        {
            error = $"ISO 286-1 covers nominal sizes above 0 up to and including {MaxNominalSize:0} mm.";
            return false;
        }

        double? itValue = GetStandardTolerance(cls.Grade, size);
        if (itValue is null)
        {
            error = $"IT{cls.Grade} is defined only up to 500 mm (ISO 286-1, Table 1).";
            return false;
        }
        double it = itValue.Value;
        int grade = cls.GradeNumber;
        int s = IndexOf(SubRanges, size);
        string id = cls.Identifier;

        // ----- JS / js: no fundamental deviation; the interval sits symmetrically (4.1, Note 3)
        if (id is "JS" or "js")
        {
            limits = new Limits(cls, size, it, it / 2, -it / 2, null, false, 0, null);
            return true;
        }

        // ----- a, b, A, B, and N above IT8, are not for sizes up to 1 mm (table footnotes)
        if (size <= 1 && id is "a" or "b" or "A" or "B")
        {
            error = $"Fundamental deviation {id} shall not be used for nominal sizes up to and including 1 mm (ISO 286-1, Tables 2 and 4, footnote a).";
            return false;
        }
        if (size <= 1 && id == "N" && grade > 8)
        {
            error = "N above IT8 shall not be used for nominal sizes up to and including 1 mm (ISO 286-1, Table 3, footnote b).";
            return false;
        }

        if (!cls.IsHole)
        {
            string column = id switch
            {
                "j" => grade switch { 5 or 6 => "j5_6", 7 => "j7", 8 => "j8", _ => "" },
                "k" => grade is >= 4 and <= 7 ? "k4_7" : "k_other",
                _ => id
            };
            if (column == "")
            {
                error = "j is tabulated for grades 5 to 8 only (ISO 286-1, Table 4). Use js for other grades.";
                return false;
            }
            double fd = ShaftDeviation[column][s];
            if (double.IsNaN(fd))
            {
                error = NotDefined(cls, size);
                return false;
            }

            // The one value the tables disagree on; see the class summary.
            string? shaftNote = id == "ef" && size > 18 && size <= 30
                ? "ISO 286-1:2010 Table 4 prints es = −25 µm for ef above 18 up to 30 mm, but Table 2 prints EF = +28 µm "
                  + "and ef lies close to the geometric mean of e and f, √(40 × 20) = 28.3. −28 µm is used."
                : null;

            // a..h: the fundamental deviation is the upper one, es; ei = es - IT (Figure 9).
            // j..zc: it is the lower one, ei; es = ei + IT.
            bool upper = Array.IndexOf(ShaftIdentifiers, id) <= Array.IndexOf(ShaftIdentifiers, "h");
            limits = upper
                ? new Limits(cls, size, it, fd, fd - it, fd, true, 0, shaftNote)
                : new Limits(cls, size, it, fd + it, fd, fd, false, 0, shaftNote);
            return true;
        }

        // ----- Holes
        if (Array.IndexOf(HoleIdentifiers, id) <= Array.IndexOf(HoleIdentifiers, "H"))
        {
            // A..H: the fundamental deviation is the lower one, EI; ES = EI + IT (Figure 8).
            double ei = HoleDeviation[id][s];
            if (double.IsNaN(ei)) { error = NotDefined(cls, size); return false; }
            limits = new Limits(cls, size, it, ei + it, ei, ei, false, 0, null);
            return true;
        }

        // J..ZC: the fundamental deviation is the upper one, ES; EI = ES - IT.
        string col;
        double delta = 0;
        if (id == "J")
        {
            col = grade switch { 6 => "J6", 7 => "J7", 8 => "J8", _ => "" };
            if (col == "")
            {
                error = "J is tabulated for grades 6 to 8 only (ISO 286-1, Table 2). Use JS for other grades.";
                return false;
            }
        }
        else if (id is "K" or "M" or "N")
        {
            // Printed as "x + delta" in the up-to-IT8 column above 3 up to 500 mm (4.3.2.5).
            col = id + (grade <= 8 ? "_le8" : "_gt8");
            if (grade <= 8) delta = Delta(grade, size);
        }
        else
        {
            // P..ZC: "up to and including IT7: as for grades above IT7, increased by delta" (Table 3).
            col = id;
            if (grade <= 7) delta = Delta(grade, size);
        }

        double fixedPart = HoleDeviation[col][s];
        if (double.IsNaN(fixedPart)) { error = NotDefined(cls, size); return false; }
        double es = fixedPart + delta;
        string? note = null;

        // Table 2, footnote b: the one tabulated exception to the delta rule.
        // ES is then the footnote's value outright, not "printed value + delta", so Delta is
        // reported as 0 rather than as the +11 that would reconcile the two.
        if (id == "M" && grade == 6 && size > 250 && size <= 315)
        {
            es = -9;
            delta = 0;
            note = "Special case, ISO 286-1 Table 2 footnote b: M6 above 250 up to and including 315 mm has ES = −9 µm instead of the −11 µm the delta rule gives.";
        }

        limits = new Limits(cls, size, it, es, es - it, es, true, delta, note);
        return true;
    }

    private static string NotDefined(ToleranceClass cls, double size)
    {
        var r = SubRangeOf(size)!.Value;
        string range = r.Above == 0 ? $"up to {r.UpTo:0} mm" : $"above {r.Above:0} up to {r.UpTo:0} mm";
        return $"{cls.Code} is not defined by ISO 286-1 for nominal sizes {range}: "
             + $"the standard leaves that cell of Table {TableFor(cls)} empty.";
    }

    private static string TableFor(ToleranceClass cls) => cls.IsHole
        ? (Array.IndexOf(HoleIdentifiers, cls.Identifier) <= Array.IndexOf(HoleIdentifiers, "M") ? "2" : "3")
        : (Array.IndexOf(ShaftIdentifiers, cls.Identifier) <= Array.IndexOf(ShaftIdentifiers, "j") ? "4" : "5");

    // =====================================================================================
    // The API the existing modules call
    // =====================================================================================

    /// <summary>
    /// Upper and lower deviation in micrometres, or null when the class is not defined at that
    /// size. Used by the interference fit (shaft and hub fields) and the gear pair (centre
    /// distance field).
    /// </summary>
    /// <remarks>
    /// One deliberate difference from <see cref="TryResolve(string?, double, out Limits, out string)"/>:
    /// for js / JS with an odd whole-micrometre IT this returns +/-(IT-1)/2, as it always has,
    /// where TryResolve returns the exact +/-IT/2 that ISO 286-1 defines. ISO 286-2 permits the
    /// rounding for JS7..JS11; this method has applied it to every grade since before the full
    /// tables existed, and the gear pair's centre distance (js6..js10) is benchmarked against it.
    /// Changing it would move those results by 0.5 um, so it is left as a separate decision.
    /// </remarks>
    public static (double upper, double lower)? TryGetDeviations(string tolerance, double diameter)
    {
        if (!TryResolve(tolerance, diameter, out var l, out _)) return null;

        if (l.FundamentalDeviation is null)
        {
            double it = l.StandardTolerance;
            bool oddWhole = it == Math.Floor(it) && ((long)it) % 2 == 1;
            double half = oddWhole ? (it - 1) / 2.0 : it / 2.0;
            return (half, -half);
        }
        return (l.Upper, l.Lower);
    }

    /// <summary>True when the tolerance code is defined at this diameter.</summary>
    public static bool IsSupported(string tolerance, double diameter)
        => TryGetDeviations(tolerance, diameter) != null;

    /// <summary>
    /// Upper and lower deviation, falling back to (0, 0) when the class is not defined.
    /// Prefer <see cref="TryGetDeviations"/> so an undefined class can be reported.
    /// </summary>
    public static (double upper, double lower) GetDeviations(string tolerance, double diameter)
        => TryGetDeviations(tolerance, diameter) ?? (0, 0);
}
