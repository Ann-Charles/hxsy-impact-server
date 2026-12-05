"""Independently review one current registered resource controller and real tail."""
import argparse
import ctypes
import datetime as dt
from pathlib import Path
import re

import skill_release_book_queue_control as queue


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True, help='Original skill-release suffix, without the skill-release- prefix')
    parser.add_argument('--controller', required=True, type=int)
    parser.add_argument('--log-date', required=True, help='Actual UTC+8 original date YYYYMMDD or YYYY-MM-DD')
    parser.add_argument('--inventory', required=True, type=Path)
    parser.add_argument('--catalog', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    queue.require(re.fullmatch('[A-Za-z0-9-]+',args.run), 'invalid original run suffix')
    raw_date = args.log_date.replace('-','')
    queue.require(re.fullmatch('[0-9]{8}',raw_date), 'explicit original log date required')
    date = dt.datetime.strptime(raw_date,'%Y%m%d').date().isoformat()
    root = queue.ROOT; output = args.output.resolve()
    queue.require(output.is_relative_to(root/'work/tmp') and not output.exists(), 'new immutable work/tmp output required')
    catalog = args.catalog.resolve(); original = queue.read(queue.bound(root,queue.read(catalog)['Bindings']['Input']))
    expected = root/'work/logs'/raw_date/('skill-release-'+args.run)
    queue.require(queue.bound(root,queue.read(catalog)['Bindings']['Input']).parent == expected
                  and original['Controller']['Skill'] == args.controller, 'Catalog belongs to another exact original run/controller')
    value = ctypes.c_longlong()
    queue.require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(value)), 'actual QPC domain unavailable')
    tools = queue.freeze(root)
    review = queue.render(root,catalog,args.inventory.resolve(),args.controller,date,value.value,output,tools)
    queue.write_new(output,review)
    # The emitted candidate must pass its own exact cold-file replay before it
    # can be presented for public intake. A rejection preserves the original.
    import subprocess, sys
    folder = queue.checked_tools(root,tools)
    completed = subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_book_queue_control.py'),
        '--worker',str(root),str(output),queue.digest(output)],cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=90)
    queue.require(completed.returncode == 0, 'written review raw replay rejected: '+completed.stderr[-2500:])
    print(completed.stdout.strip())


if __name__ == '__main__':
    main()
