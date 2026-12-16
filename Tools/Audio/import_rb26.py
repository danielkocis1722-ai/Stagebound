"""Import KCMIR0's May 2024 RB26 bank into a local Unity engine profile.
Usage: python Tools/Audio/import_rb26.py path/to/file.bank path/to/vgmstream-cli.exe
Requires numpy, soundfile and vgmstream r2168. Run from the project root.
Source: https://www.patreon.com/KCMIR0/posts/free-release-mod-103528054
"""
import hashlib
from pathlib import Path
import subprocess
import sys
import tempfile

import numpy as np
import soundfile as sf

# Estimated RPM, coast and throttle subsong IDs. The bank has no sample names.
LAYERS = [(900, 145, None), (1500, 25, 29), (2000, 116, 81),
          (2500, 119, 20), (3000, 27, 61), (3500, 75, 108),
          (4000, 38, 138), (4500, 43, 133), (5000, 152, 134),
          (5500, 83, 168), (6000, 72, 51), (6500, 149, 56),
          (7000, 50, 157), (7600, 153, 118)]
SOURCE = Path('Assets/Audio/Vehicles/R32')
DEST = Path('Assets/Resources/LocalEngines')
BANK_HASH = '64e4691bc6c91560e1577078052e4f9f82eb62069efa02c4dd4bfc38cf855f93'


def convert(bank, cli, index, path):
    subprocess.run([cli, '-i', '-s', str(index), '-o', path, bank],
                   check=True, stdout=subprocess.DEVNULL)
    data, rate = sf.read(path, always_2d=True)
    x = data.mean(axis=1)
    if not 3.5 < len(x) / rate < 4.1 or x.std() < .001:
        raise ValueError(f'Unexpected engine loop {index}')
    x -= x.mean()
    # Align the overlap to a correlated cycle before wrapping the loop.
    n = rate // 12
    tail = x[-n:]
    corr = np.correlate(x[:n + rate // 25], tail, mode='valid')
    energy = np.cumsum(np.r_[0., x[:n + rate // 25] ** 2])
    start = int(np.argmax(corr / np.sqrt(energy[n:] - energy[:-n] + 1e-12)))
    fade = np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    y = x[start:-n].copy()
    y[:n] = tail * (1 - fade) + y[:n] * fade
    y *= .19 / y.std()
    sf.write(path, .92 * np.tanh(y / .92), rate, subtype='PCM_16')


def save_meta(path, template):
    meta = Path(str(path) + '.meta')
    if not meta.exists():
        guid = hashlib.sha256(('Stagebound/RB26/' + path.name).encode()).hexdigest()[:32]
        settings = template.read_text().split('\n', 2)[2]
        meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\n' + settings)
    return meta.read_text().split('guid: ')[1].splitlines()[0]


def main(bank, cli):
    if hashlib.sha256(bank.read_bytes()).hexdigest() != BANK_HASH:
        raise ValueError('Bank version differs. Check the subsong mapping before importing.')
    with tempfile.TemporaryDirectory() as tmp:
        for rpm, coast, load in LAYERS:
            for index in (coast, load):
                if index:
                    convert(bank, cli, index, Path(tmp) / f'RB26_{index}.wav')
        DEST.mkdir(exist_ok=True)
        refs = {None: '{fileID: 0}'}
        for wav in Path(tmp).glob('*.wav'):
            target = DEST / wav.name
            guid = save_meta(target, SOURCE / 'R32_Idle_900.wav.meta')
            target.write_bytes(wav.read_bytes())
            refs[int(wav.stem.split('_')[1])] = '{fileID: 8300000, guid: ' + guid + ', type: 3}'
        template = (SOURCE / 'R32_EngineAudio.asset').read_text()
        header = template.split('  layers:')[0].replace('R32_EngineAudio', 'skyline-r32')
        body = ''.join(f'  - clip: {refs[a]}\n    loadedClip: {refs[b]}\n'
                       f'    recordedRPM: {rpm}\n    gain: 1\n' for rpm, a, b in LAYERS)
        settings = template[template.index('  idleVolume:'):].replace('volumeSmoothTime: 0.09', 'volumeSmoothTime: 0.035')
        profile = DEST / 'skyline-r32.asset'
        save_meta(profile, SOURCE / 'R32_EngineAudio.asset.meta')
        profile.write_text(header + '  layers:\n' + body + '  independentLoadLoops: 1\n' + settings)
        print(f'Imported {len(LAYERS)} RPM layers into {profile}')


if __name__ == '__main__':
    main(Path(sys.argv[1]), sys.argv[2])
