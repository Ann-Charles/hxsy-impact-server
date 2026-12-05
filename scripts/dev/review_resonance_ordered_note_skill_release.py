"""Independently review one actual current ordered-note temporary choice."""
import argparse
import ctypes
import datetime as dt
from pathlib import Path
import re
import subprocess
import sys

import skill_release_resonance_ordered_note_release as notes


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--choice', required=True, type=int)
    parser.add_argument('--log-date', required=True)
    parser.add_argument('--inventory', required=True, type=Path)
    parser.add_argument('--catalog', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args(); root = notes.ROOT
    notes.require(re.fullmatch('[A-Za-z0-9-]+', args.run), 'invalid original run suffix')
    raw_date = args.log_date.replace('-', '')
    notes.require(re.fullmatch('[0-9]{8}', raw_date), 'explicit UTC+8 date required')
    date = dt.datetime.strptime(raw_date, '%Y%m%d').date().isoformat()
    output, catalog = args.output.resolve(), args.catalog.resolve()
    notes.require(output.is_relative_to(root/'work/tmp') and not output.exists(), 'new immutable work/tmp output required')
    source = notes.read(catalog); original = notes.bound(root, source['Bindings']['Input'])
    notes.require(original.parent == root/'work/logs'/raw_date/('skill-release-'+args.run), 'Catalog belongs to a different run')
    notes.require(notes.read(original)['RequestedChoice'] == args.choice, 'different exact choice')
    value = ctypes.c_longlong()
    notes.require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(value)), 'actual QPC unavailable')
    tools = notes.freeze(root)
    review = notes.render(root, catalog, args.inventory.resolve(), args.choice, date, value.value, output, tools)
    notes.write_new(output, review)
    folder = notes.checked_tools(root, tools)
    replay = subprocess.run([sys.executable, '-I', '-B', str(folder/'skill_release_resonance_ordered_note_release.py'),
        '--worker', str(root), str(output), notes.digest(output)], cwd=root, capture_output=True, text=True, encoding='utf-8', timeout=90)
    notes.require(replay.returncode == 0, 'written review rejected by frozen raw replay: ' + replay.stderr[-2500:])
    print(replay.stdout.strip())


if __name__ == '__main__': main()
