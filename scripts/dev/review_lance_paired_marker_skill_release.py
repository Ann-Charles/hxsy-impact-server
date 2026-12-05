"""Independently review one actual resource-qualified paired-marker child."""
import argparse
import ctypes
import datetime as dt
from pathlib import Path
import re
import subprocess
import sys

import skill_release_lance_paired_marker_release as paired

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run',required=True)
    parser.add_argument('--choice',required=True,type=int)
    parser.add_argument('--log-date',required=True)
    parser.add_argument('--inventory',required=True,type=Path)
    parser.add_argument('--catalog',required=True,type=Path)
    parser.add_argument('--output',required=True,type=Path)
    args=parser.parse_args(); root=paired.ROOT
    paired.require(re.fullmatch('[A-Za-z0-9-]+',args.run),'invalid original run suffix')
    raw_date=args.log_date.replace('-','')
    paired.require(re.fullmatch('[0-9]{8}',raw_date),'explicit UTC+8 original date required')
    date=dt.datetime.strptime(raw_date,'%Y%m%d').date().isoformat()
    output=args.output.resolve(); catalog=args.catalog.resolve()
    paired.require(output.is_relative_to(root/'work/tmp') and not output.exists(),'new immutable work/tmp output required')
    source=paired.read(catalog); input_path=paired.bound(root,source['Bindings']['Input'])
    paired.require(input_path.parent==root/'work/logs'/raw_date/('skill-release-'+args.run),
        'Catalog belongs to a different actual run')
    paired.require(paired.read(input_path)['RequestedChoice']==args.choice,'different exact choice input')
    value=ctypes.c_longlong()
    paired.require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(value)),'actual QPC domain unavailable')
    tools=paired.freeze(root)
    review=paired.render(root,catalog,args.inventory.resolve(),args.choice,date,value.value,output,tools)
    paired.write_new(output,review)
    folder=paired.checked_tools(root,tools)
    replay=subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_lance_paired_marker_release.py'),
        '--worker',str(root),str(output),paired.digest(output)],cwd=root,capture_output=True,
        text=True,encoding='utf-8',timeout=90)
    paired.require(replay.returncode==0,'written review rejected by frozen raw replay: '+replay.stderr[-2500:])
    print(replay.stdout.strip())

if __name__=='__main__': main()
