#![no_std]

// Caller supplies 2048 valid f32s and 256 non-overlapping writable f64s.
#[no_mangle]
pub unsafe extern "C" fn period_rust(samples: *const f32, x: *mut f64) -> f64 {
    for i in 0..256 {
        let mut sum = 0.0;
        for j in 0..8 { sum += *samples.add(8*i+j) as f64; }
        *x.add(i) = sum;
    }
    let (mut left, mut mid, mut best, mut answer) = (0.0, 0.0, 0.0, 0.0);
    let mut positive = true;
    for lag in 1..=222 {
        let (mut ac, mut power) = (0.0, 0.0);
        for j in lag..256 {
            let (a,b) = (*x.add(j), *x.add(j-lag));
            ac += a*b;
            power += a*a + b*b;
        }
        let right = if power > 1e-10 {2.0*ac/power} else {0.0};
        if right <= 0.0 { positive = false; }
        if !positive && mid >= 0.90 && mid > left && mid >= right && mid > best {
            if answer == 0.0 { answer = (lag-1) as f64 + 0.5*(left-right)/(left-2.0*mid+right); }
            best = mid;
        }
        left = mid;
        mid = right;
    }
    answer
}
