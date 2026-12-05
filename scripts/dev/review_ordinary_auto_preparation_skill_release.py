"""Independently review one real ordinary automatic-preparation input."""
import argparse
import ctypes
import datetime as dt
from pathlib import Path
import re
import subprocess
import sys

import skill_release_ordinary_auto_preparation as auto


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--skill', required=True, type=int)
    parser.add_argument('--log-date', required=True)
    parser.add_argument('--inventory', required=True, type=Path)
    parser.add_argument('--catalog', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args(); root = auto.ROOT
    auto.require(re.fullmatch('[A-Za-z0-9-]+', args.run), 'invalid original run suffix')
    raw_date = args.log_date.replace('-', '')
    auto.require(re.fullmatch('[0-9]{8}', raw_date), 'explicit UTC+8 log date required')
    date = dt.datetime.strptime(raw_date, '%Y%m%d').date().isoformat()
    output, catalog = args.output.resolve(), args.catalog.resolve()
    auto.require(output.is_relative_to(root/'work/tmp') and not output.exists(), 'new immutable work/tmp output required')
    original = auto.bound(root, auto.read(catalog)['Bindings']['Input'])
    auto.require(original.parent == root/'work/logs'/raw_date/('skill-release-'+args.run), 'Catalog belongs to another run')
    auto.require(auto.native_input(auto.read(original))['Plan']['Skill'] == args.skill, 'different exact input')
    value = ctypes.c_longlong()
    auto.require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(value)), 'actual QPC unavailable')
    tools = auto.freeze(root)
    review = auto.render(root, catalog, args.inventory.resolve(), args.skill, date, value.value, output, tools)
    auto.write_new(output, review)
    folder = auto.checked_tools(root, tools)
    result = subprocess.run([sys.executable, '-I', '-B', str(folder/'skill_release_ordinary_auto_preparation.py'),
        '--worker', str(root), str(output), auto.digest(output)], cwd=root, capture_output=True, text=True, encoding='utf-8', timeout=90)
    auto.require(result.returncode == 0, 'written review rejected by frozen replay: ' + result.stderr[-2500:])
    print(result.stdout.strip())


if __name__ == '__main__': main()
