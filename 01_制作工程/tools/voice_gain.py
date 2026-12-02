"""Measure active-window RMS and leave headroom without rewriting the WAV."""
from functools import cache
import wave

import numpy as np


@cache
def voice_gain(path, target_db):
    with wave.open(str(path), 'rb') as audio:
        if audio.getsampwidth() != 2:
            raise ValueError(f'Expected PCM16 voice: {path}')
        samples = np.frombuffer(audio.readframes(audio.getnframes()), dtype='<i2')
        samples = samples.reshape(-1, audio.getnchannels()).astype(float) / 32768
        window = max(1, audio.getframerate() // 40)
    if not len(samples):
        return 0.0
    power = np.mean(samples ** 2, axis=1)
    starts = np.arange(0, len(power), window)
    lengths = np.diff(np.append(starts, len(power)))
    levels = np.add.reduceat(power, starts) / lengths
    active = levels >= max(float(levels.max()) * .01, 1e-8)
    if not active.any():
        return 0.0
    rms_db = 10 * np.log10(np.average(levels[active], weights=lengths[active]))
    peak_db = 20 * np.log10(np.abs(samples).max())
    return round(float(min(target_db - rms_db, -3.0 - peak_db, 6.0)), 2)
