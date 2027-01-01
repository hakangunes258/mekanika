// What to type into each calculator, by the id of the field. The values are the worked example of
// that page's reference section, so the page, its text and this file describe one calculation.
//
//   starts   'blank': Calculate has to refuse the untouched form and say why.
//            'filled': the form opens on a complete example.
//   example  the page has a "Load example" button; it is pressed before anything is typed.
//   pictures how many the PDF holds besides the logo and the drawings that are <svg> on the page.
//   flat     no 3D view: there is no part to show. Every other calculator needs one.
//   shows    text the results and the PDF have to contain. Only the odd figure, to prove that the page fed the
//            engine what was typed; whether the numbers are right is what the engine tests are for.

export const CALCULATORS = {
    'interference-fit': {
        starts: 'blank', shows: ['1.28', '318.9', '210'],
        type: {
            'nominal-diameter-d': 50, 'fit-length-l': 60, 'hub-outer-diameter-da': 90, 'shaft-fit': 's6',
            'shaft-surface-roughness-rz': 6.3, 'hub-surface-roughness-rz': 6.3, 'applied-torque': 250
        }
    },
    'taper-fit': {
        starts: 'blank', shows: ['28.37'],
        type: {
            'mean-diameter-dm': 50, 'fit-length-l': 60, 'hub-outer-diameter-da': 90, 'standard-taper': '1:10',
            'axial-displacement-s': 0.3, 'applied-torque': 250
        }
    },
    'key-connection': {
        starts: 'blank', shows: ['219.3'],
        type: {
            'shaft-diameter-d': 40, 'key-width-b': 12, 'key-height-h': 8, 'key-length-total-l': 50,
            'keyway-depth-in-shaft-t': 5, 'keyway-depth-in-hub-t': 3.3, 'applied-torque-t': 500
        }
    },
    'clamp-connection': {
        starts: 'blank', shows: ['33.7', '333.3'],
        type: {
            'shaft-diameter-d': 40, 'clamp-outer-diameter-da': 70, 'clamp-length-l': 50, 'slit-width-b': 4,
            'number-of-bolts': 2, 'tightening-torque-ma': 25, 'applied-torque-t': 200
        }
    },
    'gear-pair': { starts: 'filled', type: { 'power-p': 4 } },
    'internal-gear': { starts: 'filled', type: { 'power-p': 3 } },
    'single-bolt': {
        starts: 'blank', shows: ['37.77'],
        type: {
            'bolt-size': 'M12', 'bolt-length': 60, 'outer-diameter-of-clamped-parts-da': 36,
            'min-axial-force-fa-min': 2000, 'max-axial-force-fa-max': 10000, 'required-residual-clamp-force-f-kerf': 4000
        }
    },
    'ball-bearing': {
        starts: 'blank', shows: ['3811'],
        type: { 'select-bearing': '6205', 'radial-load-fr': 2000, 'axial-load-fa': 400, 'rotational-speed-n': 1500 }
    },
    'roller-bearing': {
        starts: 'blank', shows: ['4800'],
        type: { 'select-bearing': 'NU205E', 'radial-load-fr': 4000, 'rotational-speed-n': 1500, 'machine-factor-fw': '1.2' }
    },
    'compression-spring': {
        starts: 'blank', shows: ['7.46'],
        type: { 'wire-diameter-d': 3, 'mean-coil-diameter-dm': 24, 'free-length-l': 80, 'active-coils-n': 8, 'working-length-l-l-0-free-length-unloaded-l': 55 }
    },
    'extension-spring': {
        starts: 'blank', shows: ['0.995'],
        type: {
            'wire-diameter-d': 2, 'mean-coil-diameter-dm': 16, 'active-coils-n': 40, 'initial-tension-f': 20,
            'operating-position-1-deflection-s': 10, 'operating-position-2-deflection-s': 30
        }
    },
    'torsion-spring': {
        starts: 'blank', shows: ['13.024'],
        type: {
            'wire-diameter-d': 2.5, 'mean-coil-diameter-dm': 20, 'active-coils-n': 8, 'mandrel-diameter': 15,
            'leg-1-length-l': 40, 'leg-2-length-l': 40,
            'position-1-deflection-angle': 30, 'position-2-deflection-angle': 90
        }
    },
    'disc-spring': {
        starts: 'blank', shows: ['2335.8'],
        type: {
            'outer-diameter-d-e': 40, 'inner-diameter-d-i': 20.4, 'material-thickness-t': 2.25, 'free-overall-height-l-0': 3.15,
            'discs-in-parallel-n': 2, 'sets-in-series-i': 3, 'position-1-deflection-s': 0.225, 'position-2-deflection-s': 0.675
        }
    },
    'limits-fits': { starts: 'filled', flat: true, shows: ['H7/f6'], type: { 'nominal-size-d': 36, 'deviation-2': 'f' } },
    'tolerance-stack-up': { starts: 'blank', flat: true, shows: ['0.195', '0.961'], example: true, type: {} },
    'o-ring': { starts: 'blank', shows: ['80.6', '1.76'], example: true, type: {} },
    'shaft': { starts: 'blank', shows: ['112.7'], example: true, type: {} },
    'bolt-circle': { starts: 'blank', shows: ['22.33', '1.26'], example: true, type: {} },
    'spline': { starts: 'blank', shows: ['5.30', '1109'], example: true, type: {} },
    'buckling': { starts: 'blank', shows: ['107.15', '4.34'], example: true, type: {} },
    'gear-train': { starts: 'blank', shows: ['32.6', '6071'], example: true, type: {} },
    'planetary-gear': { starts: 'blank', shows: ['4.5714', '2381'], example: true, type: {} },
    'moment-of-inertia': {
        starts: 'filled', shows: ['117.750'], pictures: 2,          // the section to scale and that picture's transparency
        type: { 'dim-width-b': 100, 'dim-height-h': 150 }
    }
};
