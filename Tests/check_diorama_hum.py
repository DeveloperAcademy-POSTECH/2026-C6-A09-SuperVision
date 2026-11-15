"""Validate the original, periodic floating hum asset without an audio device."""
from pathlib import Path
import math
import struct
import wave
repo = Path(__file__).resolve().parents[1]
asset = repo / "DYNO unity/Assets/Resources/ClimbingAudio/DioramaHum.wav"
with wave.open(str(asset)) as f:
    assert (f.getnchannels(), f.getsampwidth(), f.getframerate(), f.getnframes()) == (1, 2, 48000, 192000)
    values = [v / 32768 for v in struct.unpack("<192000h", f.readframes(f.getnframes()))]
assert max(map(abs, values)) < .45, "No clipping or excessively hot asset"
assert abs(sum(values) / len(values)) < .00001, "No DC offset"
assert abs(values[-1] - values[0]) < .01, "Loop seam must remain smooth"
energy = math.sqrt(sum(v*v for v in values) / len(values))
assert .1 < energy < .2, "Quiet, usable source level"
meta = Path(str(asset) + ".meta").read_text()
assert "compressionFormat: 0" in meta and "normalize: 0" in meta, "Preserve the designed loop and gain"
print("DIORAMA_HUM_PASS mono/48k/4s/unclipped/DC-free/loop seam/PCM gain; rms=", round(energy, 4))
