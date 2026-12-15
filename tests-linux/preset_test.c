/*
 * The equalizer presets, measured through the same filters the microphone filter runs (plugin/mm_eq.h).
 *
 * 1.7.3.27: this is the record of what each preset does to the sound. It prints the response of every preset at
 * 60, 120, 300, 1000, 3000 and 6000 Hz, and it fails if any preset brings a low cut: since 1.7.3.27 the voice
 * clean-up's high-pass is the only low cut in the chain, and a preset that added a second one is the bug this
 * test exists to catch.
 *
 * The presets are read from tests-linux/presets.txt, the same file the C# tests read, so the window's table and
 * the filter's table cannot drift apart without a test going red.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include "../plugin/mm_eq.h"

#define RATE 48000.0
#define MEASURE_HZ 6

static const double measure[MEASURE_HZ] = { 60.0, 120.0, 300.0, 1000.0, 3000.0, 6000.0 };

/* One preset line: name, low cut, bass, low-mid, presence, treble, preamp. */
typedef struct Row {
    char name[64];
    MMEqParams p;
} Row;

/* The response of one preset at one frequency, in dB, measured by running a tone through the filter. */
static double response_db(const MMEqParams* p, double hz)
{
    MMEq eq;
    float x[1];
    double i, n = RATE * 1.0, sum = 0.0, in_sum = 0.0, amp = 0.25;
    int k;
    memset(&eq, 0, sizeof(eq));
    mm_eq_set(&eq, p, RATE, 0);
    for (k = 0; k < (int)n; k++) {
        i = (double)k;
        x[0] = (float)(amp * sin(2.0 * 3.14159265358979323846 * hz * i / RATE));
        mm_eq_sample(&eq, x, 1);
        if (i > n * 0.5) { sum += (double)x[0] * (double)x[0]; in_sum += amp * amp * 0.5; }
    }
    if (sum <= 1e-30 || in_sum <= 0.0) return -200.0;
    return 10.0 * log10(sum / in_sum);
}

static int read_rows(const char* path, Row* rows, int max)
{
    FILE* f = fopen(path, "r");
    char line[512];
    int n = 0;
    if (!f) { printf("could not open %s\n", path); return -1; }
    while (fgets(line, sizeof(line), f)) {
        char* hash = strchr(line, '#');
        int lc;
        Row r;
        if (hash) *hash = 0;
        if (line[0] == '\n' || line[0] == '\r' || line[0] == 0) continue;
        memset(&r, 0, sizeof(r));
        if (sscanf(line, " %63[^,],%d,%lf,%lf,%lf,%lf,%lf", r.name, &lc,
                   &r.p.bass_db, &r.p.low_mid_db, &r.p.presence_db, &r.p.treble_db, &r.p.preamp_db) != 7) {
            printf("bad preset line: %s\n", line);
            fclose(f);
            return -1;
        }
        r.p.on = 1;
        r.p.low_cut_hz = lc;
        if (n < max) rows[n++] = r;
    }
    fclose(f);
    return n;
}

int main(int argc, char** argv)
{
    const char* path = argc > 1 ? argv[1] : "presets.txt";
    Row rows[32];
    int n, i, m, failed = 0;

    n = read_rows(path, rows, 32);
    if (n <= 0) { printf("FAIL presets: no presets read from %s\n", path); return 1; }

    printf("equalizer presets, measured through the filter's own equalizer (plugin/mm_eq.h), 48 kHz, dB at each frequency\n");
    printf("%-14s %8s %8s %8s %8s %8s %8s\n", "preset", "60 Hz", "120 Hz", "300 Hz", "1 kHz", "3 kHz", "6 kHz");
    for (i = 0; i < n; i++) {
        double v[MEASURE_HZ];
        for (m = 0; m < MEASURE_HZ; m++) v[m] = response_db(&rows[i].p, measure[m]);
        printf("%-14s %+8.1f %+8.1f %+8.1f %+8.1f %+8.1f %+8.1f\n", rows[i].name,
               v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    /* No preset may bring a low cut: the voice clean-up's high-pass is the only low cut in the chain. */
    for (i = 0; i < n; i++)
        if (rows[i].p.low_cut_hz != 0) {
            printf("FAIL presets: %s brings a %d Hz low cut; no preset may bring one since 1.7.3.27\n", rows[i].name, rows[i].p.low_cut_hz);
            failed++;
        }
    if (failed == 0) printf("PASS presets: no preset brings a low cut; the voice clean-up's high-pass is the only one\n");

    /* Natural must be exactly flat: it is the "off" choice and it is what he hears when he picks it. */
    {
        double worst = 0.0;
        for (m = 0; m < MEASURE_HZ; m++) { double d = fabs(response_db(&rows[0].p, measure[m])); if (d > worst) worst = d; }
        if (worst > 0.05) { printf("FAIL presets: Natural is not flat (%.2f dB)\n", worst); failed++; }
        else printf("PASS presets: Natural is flat, within %.2f dB at every measured frequency\n", worst);
    }

    /* The three new ones must do the thing their names promise, measured. */
    for (i = 0; i < n; i++) {
        if (strcmp(rows[i].name, "DeepVoice") == 0) {
            double at120 = response_db(&rows[i].p, 120.0), at60 = response_db(&rows[i].p, 60.0);
            if (at120 < 1.5 || at60 < 3.0) { printf("FAIL presets: Deep voice does not give weight at 120 Hz (%.1f dB at 120, %.1f at 60)\n", at120, at60); failed++; }
            else printf("PASS presets: Deep voice adds weight at the bottom: %+.1f dB at 120 Hz, %+.1f dB at 60 Hz, and no low cut\n", at120, at60);
        }
        if (strcmp(rows[i].name, "NoisyRoom") == 0) {
            double at60 = response_db(&rows[i].p, 60.0), at3k = response_db(&rows[i].p, 3000.0), at1k = response_db(&rows[i].p, 1000.0);
            if (at60 > -0.5 || at3k < 1.5 || fabs(at1k) > 1.0) { printf("FAIL presets: Noisy room does not trim the bottom and lift the words (%.1f at 60, %.1f at 1k, %.1f at 3k)\n", at60, at1k, at3k); failed++; }
            else printf("PASS presets: Noisy room trims the bottom (%+.1f dB at 60 Hz) and lifts the words (%+.1f dB at 3 kHz) with the voice band left alone (%+.1f dB at 1 kHz)\n", at60, at3k, at1k);
        }
        if (strcmp(rows[i].name, "QuietTalker") == 0) {
            double at3k = response_db(&rows[i].p, 3000.0), at1k = response_db(&rows[i].p, 1000.0);
            if (at3k < 2.0 || fabs(at1k) > 1.5) { printf("FAIL presets: Quiet talker does not lift presence (%.1f at 3k, %.1f at 1k)\n", at3k, at1k); failed++; }
            else printf("PASS presets: Quiet talker lifts presence (%+.1f dB at 3 kHz) and leaves the voice band near flat (%+.1f dB at 1 kHz); the compressor is what brings a soft voice up\n", at3k, at1k);
        }
    }

    printf("%d failed\n", failed);
    return failed ? 1 : 0;
}
