"""Review one actual linked effect-only self child, never a direct child cast."""
import argparse
import ctypes
import datetime as dt
from pathlib import Path
import re
import subprocess
import sys

import skill_release_linked_self_effect as linked


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for name in ('run','log-date'): p.add_argument('--'+name,required=True)
    p.add_argument('--child',required=True,type=int)
    for name in ('inventory','catalog','output'): p.add_argument('--'+name,required=True,type=Path)
    a=p.parse_args(); root=linked.ROOT; date=a.log_date.replace('-','')
    linked.require(re.fullmatch('[A-Za-z0-9-]+',a.run) and re.fullmatch('[0-9]{8}',date),'explicit run/date required')
    date=dt.datetime.strptime(date,'%Y%m%d').date().isoformat()
    catalog=a.catalog.resolve(); output=a.output.resolve()
    linked.require(output.is_relative_to(root/'work/tmp') and not output.exists(),'new work/tmp output required')
    source=linked.read(catalog)
    linked.require(linked.bound(root,source['Bindings']['Input']).parent==root/'work/logs'/date.replace('-','')/('skill-release-'+a.run),'different actual run')
    value=ctypes.c_longlong()
    linked.require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(value)),'actual QPC domain unavailable')
    tools=linked.freeze(root)
    review=linked.render(root,catalog,a.inventory.resolve(),a.child,date,value.value,output,tools)
    linked.write_new(output,review)
    folder=linked.checked_tools(root,tools)
    result=subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_linked_self_effect.py'),
        '--worker',str(root),str(output),linked.digest(output)],cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
    linked.require(result.returncode==0,'frozen raw replay rejected written review: '+result.stderr[-2500:])
    print(result.stdout.strip())


if __name__=='__main__': main()
