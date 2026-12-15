import numpy as np, subprocess, sys

RATE = 48000
OLD = '/tmp/work/dyn_ref_old'
NEW = '/tmp/work/dyn_ref_new'

def run(exe, audio, args):
    p = subprocess.run([exe] + [str(a) for a in args], input=audio.astype('<f4').tobytes(), capture_output=True)
    assert p.returncode == 0, p.stderr
    return np.frombuffer(p.stdout, dtype='<f4').reshape(-1, 2)

def tone(freq, n, amp, rate=RATE):
    t = np.arange(n) / rate
    return amp * np.sin(2 * np.pi * freq * t)

def stereo(x): return np.stack([x, x], axis=1)
def rms_db(x): return 20 * np.log10(np.sqrt(np.mean(x**2)) + 1e-12)

fails = []
def check(ok, name, detail=''):
    print(('PASS ' if ok else 'FAIL ') + name + ('  ' + detail if detail else ''))
    if not ok: fails.append(name)

n = RATE * 2
rng = np.random.default_rng(7)
noise = stereo((rng.standard_normal(n) * 0.1).astype(np.float64))

# ---------- A. Regression ----------
cases = [
    [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,0],
    [RATE, 1,80,6,-6,6,-6,3, 1,-24,4,10,200,2,0],
    [RATE, 1,0,0,0,0,0,0, 1,-30,8,3,100,6,-3],
]
for i, args in enumerate(cases):
    a = run(OLD, noise, args); b = run(NEW, noise, args)
    check(np.array_equal(a, b), f'regression case {i+1}: merged (sib off) == 1.2.0', f'max diff {np.abs(a-b).max():.2e}')
args_fade = cases[1] + [n//2] + cases[2][1:]
a = run(OLD, noise, args_fade); b = run(NEW, noise, args_fade)
check(np.array_equal(a, b), 'regression fade: settings switch identical', f'max diff {np.abs(a-b).max():.2e}')

# ---------- B. Equalizer ----------
eq_args = [RATE, 1,0,6,-6,6,-6,3, 0,-24,2,10,200,0,0]  # bass+6 lowmid-6 presence+6 treble-6 preamp+3
print('--- EQ probe (preamp +3 dB included) ---')
def probe(f, args=eq_args):
    x = stereo(tone(f, n, 0.05))
    y = run(NEW, x, args)
    return rms_db(y[RATE//2:, 0]) - rms_db(x[RATE//2:, 0])
g40, g120, g240 = probe(40, [RATE, 1,0,6,0,0,0,3, 0,-24,2,10,200,0,0]), probe(120, [RATE, 1,0,6,0,0,0,3, 0,-24,2,10,200,0,0]), probe(240, [RATE, 1,0,6,0,0,0,3, 0,-24,2,10,200,0,0])
print(f'  bass shelf +6: 40 Hz {g40:+.2f}, 120 Hz {g120:+.2f}, 240 Hz {g240:+.2f} dB')
check(8.0 < g40 < 9.5, 'EQ bass shelf full +6 below corner (+3 preamp)', f'{g40:+.2f} dB')
check(g40 > g120 > g240 > 2.5, 'EQ bass shelf falls off above 120 Hz', f'{g40:.1f}>{g120:.1f}>{g240:.1f}')
g300, g1000 = probe(300), probe(1000)
check(abs(g300 - (-3)) < 1.5, 'EQ low-mid -6 at 300 Hz (+3 preamp)', f'{g300:+.2f} dB')
check(abs(g1000 - 3) < 1.0, 'EQ 1 kHz flat (+3 preamp)', f'{g1000:+.2f} dB')
g3500, g16000, g8000 = probe(3500), probe(16000), probe(8000)
print(f'  treble shelf -6: 8 kHz {g8000:+.2f}, 16 kHz {g16000:+.2f} dB')
check(abs(g3500 - 9) < 1.5, 'EQ presence +6 at 3.5 kHz (+3 preamp)', f'{g3500:+.2f} dB')
check(-4.0 < g16000 < -2.0, 'EQ treble shelf -6 well above corner (+3 preamp)', f'{g16000:+.2f} dB')
check(g3500 > g8000 > g16000, 'EQ treble falls from 8 kHz upward')
eq_lc = [RATE, 1,100,0,0,0,0,0, 0,-24,2,10,200,0,0]
check(probe(30, eq_lc) < -15, 'low cut 100 Hz: 30 Hz cut', f'{probe(30, eq_lc):+.2f} dB')
check(abs(probe(100, eq_lc) + 3) < 0.7, 'low cut 100 Hz: -3 dB at corner', f'{probe(100, eq_lc):+.2f} dB')
check(abs(probe(400, eq_lc)) < 1.0, 'low cut leaves 400 Hz alone', f'{probe(400, eq_lc):+.2f} dB')

# passthrough when all off: identical but delayed by the limiter lookahead (1.5 ms)
x = stereo(tone(1000, n, 0.05))
y = run(NEW, x, [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,0])
la = 72
same = np.array_equal(y[la:].astype('<f4'), x[:-la].astype('<f4'))
check(same and np.abs(y[:la]).max() == 0, f'all off: bit-transparent with {la}-sample lookahead delay (1.5 ms, expected)')

# ---------- C. Compressor ----------
print('--- Compressor ---')
comp_args = [RATE, 0,0,0,0,0,0,0, 1,-24,4,10,200,0,0]
x = stereo(tone(1000, n, 10**(-12/20)))
y = run(NEW, x, comp_args)
red = rms_db(x[RATE//2:, 0]) - rms_db(y[RATE//2:, 0])
# sine at -12 dBFS reads -12.0 dB; over = 12 dB above threshold; ratio 4 -> 9 dB reduction
check(8.0 < red < 10.0, 'compressor: -12 dBFS, thr -24, ratio 4 -> ~9 dB down', f'{red:.2f} dB')
x = stereo(tone(1000, n, 10**(-45/20)))
y = run(NEW, x, comp_args)
check(abs(rms_db(x[RATE//2:, 0]) - rms_db(y[RATE//2:, 0])) < 1.0, 'compressor leaves quiet tone alone')
comp_mk = [RATE, 0,0,0,0,0,0,0, 1,-24,4,10,200,6,0]
x = stereo(tone(1000, n, 10**(-12/20)))
y = run(NEW, x, comp_mk)
g = rms_db(y[RATE//2:, 0]) - rms_db(x[RATE//2:, 0])
check(abs(g + 3) < 1.0, 'makeup +6: net -3 dB on speech (9 down, 6 up)', f'{g:+.2f} dB')
# makeup must NOT raise near-silence: at -60 dBFS (>30 dB below threshold) the guard keeps it off
y = run(NEW, stereo(tone(1000, n, 10**(-60/20))), comp_mk)
g = rms_db(y[RATE//2:, 0]) - rms_db(stereo(tone(1000, n, 10**(-60/20)))[RATE//2:, 0])
check(abs(g) < 1.0, 'makeup does not raise near-silence (hiss guard, < -54 dBFS)', f'{g:+.2f} dB')
# but at -45 dBFS the design deliberately keeps makeup (guard fades in over -54..-44)
y = run(NEW, stereo(tone(1000, n, 10**(-45/20))), comp_mk)
g = rms_db(y[RATE//2:, 0]) - rms_db(stereo(tone(1000, n, 10**(-45/20)))[RATE//2:, 0])
print(f'  (by design, makeup at -45 dBFS: {g:+.2f} dB)')
y = run(NEW, x, [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,-6])
check(abs(rms_db(y[RATE//2:, 0]) - rms_db(x[RATE//2:, 0]) + 6) < 0.3, 'output gain -6 dB')
# compressor turns off cleanly: glide to unity
a = run(OLD, x, [RATE, 0,0,0,0,0,0,0, 1,-24,4,10,200,0,0, n//2, 0,0,0,0,0,0,0, 0,-24,4,10,200,0,0])
tail = rms_db(a[-RATE//4:, 0]) - rms_db(x[-RATE//4:, 0])
check(abs(tail) < 0.5, 'compressor off mid-stream: gain returns to unity', f'{tail:+.2f} dB')

# ---------- D. Limiter ----------
lim_args = [RATE, 1,0,0,0,0,0,0, 0,-24,2,10,200,0,0]
x = stereo(tone(1000, n, 1.4))
y = run(NEW, x, lim_args)
peak = np.abs(y[RATE//4:]).max()
check(peak <= 0.8913 and peak > 0.80, 'limiter holds -1 dBFS ceiling, sound still passes', f'peak {peak:.4f}')

# ---------- E. S-boost ----------
print('--- S-boost ---')
t = np.arange(n) / RATE
voice = (0.09*np.sin(2*np.pi*180*t) + 0.05*np.sin(2*np.pi*360*t) + 0.03*np.sin(2*np.pi*720*t))
burst = ((t % 0.4) < 0.08).astype(float)
s_sound = 0.02 * np.sin(2*np.pi*6500*t) * burst          # ~-34 dBFS while sounding, well under the voice
hiss = rng.standard_normal(n) * 10**(-55/20)
x = stereo(voice + s_sound + hiss)
sib_on  = [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,0, 1,6,6000,-18,35]
sib_off = [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,0, 0,6,6000,-18,35]
y_on = run(NEW, x, sib_on); y_off = run(NEW, x, sib_off)
edge = np.convolve(burst, np.ones(480)/480, mode='same')
core = (burst > 0.5) & (edge > 0.99)
def band_power(sig, f0, bw=500):
    seg = sig[:, 0] * np.hanning(len(sig))
    sp = np.abs(np.fft.rfft(seg))**2
    fr = np.fft.rfftfreq(len(sig), 1/RATE)
    return sp[(fr > f0-bw) & (fr < f0+bw)].sum()
g_s = 10*np.log10(band_power(y_on[core], 6500) / band_power(y_off[core], 6500))
g_voice = 10*np.log10(band_power(y_on[core], 360, 200) / band_power(y_off[core], 360, 200))
tail_free = np.convolve(burst, np.ones(int(0.15*RATE)), mode='same') < 1e-9  # 150 ms after each burst end
quiet = (burst < 0.5) & tail_free & (np.arange(n) > RATE//2)
g_hiss = 10*np.log10(band_power(y_on[quiet], 6500) / band_power(y_off[quiet], 6500))
print(f'  s band during bursts: {g_s:+.2f} dB; voice band: {g_voice:+.2f} dB; hiss-only parts: {g_hiss:+.2f} dB')
check(4.5 < g_s < 7.5, 's-boost lifts weak s about +6 dB at default (sens -18)', f'{g_s:+.2f} dB')
check(abs(g_voice) < 0.6, 's-boost leaves the voice body unchanged', f'{g_voice:+.2f} dB')
check(abs(g_hiss) < 0.6, 's-boost leaves quiet hiss alone (gate)', f'{g_hiss:+.2f} dB')
# old sens -12 default would have missed this weak s (documents why default is -18)
y_old = run(NEW, x, [RATE, 0,0,0,0,0,0,0, 0,-24,2,10,200,0,0, 1,6,6000,-12,35])
g_old = 10*np.log10(band_power(y_old[core], 6500) / band_power(y_off[core], 6500))
print(f'  (for comparison, sens -12 lifts this weak s only {g_old:+.2f} dB)')
# no s at all: untouched
x2 = stereo(voice)
a = run(NEW, x2, sib_on); b = run(NEW, x2, sib_off)
check(np.abs(a - b).max() < 1e-4, 's-boost does nothing when no s sounds', f'max diff {np.abs(a-b).max():.2e}')
# regression again with sib module active but sib off must equal pristine
a = run(OLD, noise, cases[1]); b = run(NEW, noise, cases[1] + [0,6,6000,-18,35])
check(np.array_equal(a, b), 'sib off via args: still identical to 1.2.0')

print()
print('FAILURES:', len(fails), fails)
sys.exit(1 if fails else 0)
