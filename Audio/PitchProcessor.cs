namespace Fretline.Audio;

public sealed class PitchProcessor
{
    const int Hop = 128;
    readonly int rate;
    readonly float[] ring, frame;
    readonly MpmEstimator estimator;
    double attemptThreshold;
    int writeIndex, filled, hopCount, candidate = -1, confirmations, lastMidi = -1, generation;
    double attackEnergy, previousEnergy, attackMs = double.NegativeInfinity, armedAt;
    bool freshAttackRequired;
    bool attackReady = true, attemptPending;
    int? targetMidi;
    int quietSamples, previousNote = -1;
    double lastVoicedMs, candidateStartMs;
    double transitionUntilMs = double.NegativeInfinity;
    const double WrongNoteSettleMs = 110;
    const double WrongNoteHoldMs = 20;
    const double TransitionBreakMs = 12;
    const double TransitionHoldMs = 35;
    const double TransitionWindowMs = 120;

    public PitchProcessor(int rate, int window, double attemptThreshold = 0.039810717055349734)
    {
        if (window is not (2048 or 4096 or 8192)) throw new ArgumentException("Window must be 2048, 4096 or 8192.");
        if (!double.IsFinite(attemptThreshold) || attemptThreshold <= 0 || attemptThreshold > 1) throw new ArgumentException("Attempt threshold must be a positive RMS level.");
        this.attemptThreshold = attemptThreshold;
        this.rate = rate; ring = new float[window]; frame = new float[window]; estimator = new(window);
    }
    public void Reset(int epoch, bool clear, double now, int? target = null)
    {
        targetMidi = target;
        previousNote = -1;
        transitionUntilMs = double.NegativeInfinity;
        generation = epoch; freshAttackRequired = lastMidi >= 0; candidate = -1; confirmations = 0;
        armedAt = now; attackMs = double.NegativeInfinity;
        attemptPending = false;
        // Preserve the live volume envelope across prompt / playback resets:
        // clearing pitch history must not turn a held note into a fresh pluck.
        if (clear) { filled = 0; writeIndex = 0; hopCount = 0; attackEnergy = 0; lastMidi = -1; freshAttackRequired = false; }
    }
    public void SetAttemptThreshold(double value)
    {
        if (!double.IsFinite(value) || value <= 0 || value > 1) throw new ArgumentException("Attempt threshold must be a positive RMS level.");
        attemptThreshold = value;
        attemptPending = false;
        quietSamples = 0;
        transitionUntilMs = double.NegativeInfinity;
        attackReady = previousEnergy < value * 0.5;
    }
    public DetectionEvent? Push(float sample, double timestamp)
    {
        ring[writeIndex] = sample; writeIndex = (writeIndex + 1) % ring.Length;
        filled = Math.Min(filled + 1, ring.Length); attackEnergy += sample * (double)sample;
        if (++hopCount < Hop) return null;
        hopCount = 0;
        double shortRms = Math.Sqrt(attackEnergy / Hop); attackEnergy = 0;
        // A brief mute is enough to separate two plucks even if the slow
        // peak envelope is still high. Ignore individual waveform troughs.
        quietSamples = shortRms < attemptThreshold * .5 ? Math.Min(rate, quietSamples + Hop) : 0;
        if (previousEnergy < attemptThreshold * .5 || quietSamples >= rate * .018) attackReady = true;
        // A bass waveform can have several large peaks within its first cycle.
        // Keep the first timestamp as the envelope rises through that cycle.
        bool newRise = (!attemptPending || timestamp - attackMs > 35)
            && shortRms > previousEnergy * 1.8 + attemptThreshold * 0.25;
        if (shortRms >= attemptThreshold && (attackReady || newRise))
        {
            attackReady = false;
            // The energy block can straddle the prompt's arm time.
            attackMs = Math.Max(armedAt, timestamp - (Hop - 1) * 1000d / rate);
            attemptPending = timestamp >= armedAt;
            if (attemptPending)
            {
                // A new pluck must not confirm the previous ringing note using
                // mostly pre-attack samples still in the analysis window.
                if (lastMidi >= 0 || candidate >= 0) filled = Hop;
                candidate = -1;
                confirmations = 0;
                transitionUntilMs = double.NegativeInfinity;
                lastMidi = -1; freshAttackRequired = false;
            }
        }
        // Hold an envelope across bass waveform troughs so each cycle is not
        // mistaken for a new pluck; rising energy still captures fresh attacks.
        previousEnergy = Math.Max(shortRms, previousEnergy * Math.Exp(-Hop / (rate * 0.09)));
        if (timestamp - attackMs > 400) attemptPending = false;
        if (filled < ring.Length) return null;
        Array.Copy(ring, writeIndex, frame, 0, ring.Length - writeIndex);
        Array.Copy(ring, 0, frame, ring.Length - writeIndex, writeIndex);
        double energy = 0; foreach (float x in frame) energy += x * (double)x;
        double rms = Math.Sqrt(energy / frame.Length);
        if (rms < Math.Min(0.01, attemptThreshold * 0.5))
        {
            candidate = -1; confirmations = 0; lastMidi = -1; freshAttackRequired = false;
            return new(generation, null, false, timestamp, timestamp, rms, "confirmation");
        }
        var pitch = estimator.Find(frame, rate);
        if (!double.IsFinite(pitch.Frequency) || pitch.Frequency is < 25 or > 1600 || pitch.Clarity < 0.9)
        { candidate = -1; confirmations = 0; return new(generation, null, false, timestamp, timestamp, rms, "confirmation"); }
        double exact = 69 + 12 * Math.Log2(pitch.Frequency / 440);
        int midi = (int)Math.Round(exact); double cents = (exact - midi) * 100;
        var detected = new PitchFrame(midi, pitch.Frequency, cents, pitch.Clarity, rms);
        double breakMs = timestamp - lastVoicedMs;
        lastVoicedMs = timestamp;
        if (Math.Abs(cents) > 45) { candidate = -1; confirmations = 0; return new(generation, detected, false, timestamp, timestamp, rms, "confirmation"); }
        if (candidate == midi) confirmations++;
        else
        {
            // A new pluck can replace a ringing note without getting louder.
            // Require a break in periodicity followed by a different, sustained
            // pitch. A continuous harmonic change alone isn't a new attack.
            if (targetMidi != midi) transitionUntilMs = double.NegativeInfinity;
            else if (previousNote >= 0 && previousNote != midi && breakMs >= TransitionBreakMs &&
                timestamp >= armedAt && rms >= attemptThreshold)
                transitionUntilMs = timestamp + TransitionWindowMs;
            candidateStartMs = timestamp;
            candidate = midi;
            confirmations = 1;
        }
        if (confirmations >= 2) previousNote = midi;

        // Keep fast confirmations for the target. Give an apparent miss time
        // to settle so the tail of the previous note can't consume the pluck.
        bool matching = targetMidi == midi;
        bool settled = targetMidi == null || matching ||
            (timestamp - attackMs >= WrongNoteSettleMs && timestamp - candidateStartMs >= WrongNoteHoldMs);
        bool stable = confirmations >= 2 && attemptPending && settled && rms >= attemptThreshold * .5;
        bool transition = !attemptPending && matching && timestamp <= transitionUntilMs &&
            timestamp - candidateStartMs >= TransitionHoldMs && rms >= attemptThreshold;
        if (freshAttackRequired && midi == lastMidi) stable = transition = false;
        string basis = "confirmation"; double judgedMs = timestamp;
        if (stable || transition)
        {
            transitionUntilMs = double.NegativeInfinity;
            lastMidi = midi; freshAttackRequired = false;
            attemptPending = false;
            judgedMs = transition ? candidateStartMs : attackMs;
            basis = transition ? "transition" : "attack";
        }
        return new(generation, detected, stable || transition, judgedMs, timestamp, rms, basis);
    }
}
