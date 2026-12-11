"""Reproduce the additive product-bound T02 probes on a locked built candidate.

Build the solution and the two probe projects with the same exact local feed
and cache. Run product-provider/prepare_probe.py before restoring/building the
provider probe. This runner does not restore packages, change the product,
or contact a real provider/database. Use a network-isolated test environment.
"""
import argparse
import os
from pathlib import Path
import subprocess
import sys

p=argparse.ArgumentParser(description=__doc__)
p.add_argument("--dotnet",required=True)
p.add_argument("--module",required=True,type=Path)
p.add_argument("--work",required=True,type=Path)
p.add_argument("--phase",choices=["red","green"],required=True)
a=p.parse_args()
here=Path(__file__).resolve().parent
a.work=a.work.resolve()
a.work.mkdir(exist_ok=False,parents=True)
host=here/"host-cancellation/bin/Release/net11.0/Probe.dll"
provider=here/"product-provider/bin/Release/net11.0/Probe.dll"
schema=here/"passage-wire-schemas.json"
for item in (a.module,host,provider,schema):
    assert item.is_file(), item

def run(name,cmd,expected,markers):
    r=subprocess.run([str(x) for x in cmd],capture_output=True,timeout=90,stdin=subprocess.DEVNULL)
    (a.work/(name+".stdout")).write_bytes(r.stdout)
    (a.work/(name+".stderr")).write_bytes(r.stderr)
    print(r.stdout.decode(errors="replace"),end="")
    assert r.returncode==expected,(name,r.returncode,expected)
    for marker in markers:
        assert marker.encode() in r.stdout,(name,marker)
    return r.stdout

run("fixture-control",[a.dotnet,host,a.module,a.work/"host-control","control"],0,
    ["C-FIXTURE-KnowledgeQuery=PASS","C-FIXTURE-Agentic=PASS"])
if a.phase=="red":
    run("host-red",[a.dotnet,host,a.module,a.work/"host-red","suite"],3,
        ["C00-PUBLIC-CALLER-TOKEN=RED","C01-INTERNAL-ADMISSION=RED","BEHAVIOR=NOT_RUN_API_MISSING"])
    run("provider-red",[a.dotnet,provider,a.module,a.work/"provider-red",schema],3,
        ["P00-PRODUCT-PROVIDER-FACTORY=RED","BEHAVIOR=NOT_RUN_API_MISSING"])
    print("T02_STRUCTURAL_RED_ACCEPTANCE_PASS")
else:
    run("host-green",[a.dotnet,host,a.module,a.work/"host-green","suite"],0,
        ["C00-PUBLIC-CALLER-TOKEN=PASS","C01-INTERNAL-ADMISSION=PASS",
         "TOTAL=10 PASS=10 FAIL=0"])
    if os.name=="posix":
        run("host-signals",[sys.executable,here/"host-cancellation/verify_signals.py",
            "--dotnet",a.dotnet,"--probe",host,"--module",a.module,
            "--work",a.work/"host-signals"],0,["SIGINT=PASS","SIGTERM=PASS","POSIX_HOST_STOP_ACCEPTANCE_PASS"])
    else:
        print("POSIX_HOST_STOP_NOT_RUN_ON_THIS_OS")
    run("provider-wire-capture",[a.dotnet,provider,a.module,a.work/"provider-wire",schema],0,
        ["P00-PRODUCT-PROVIDER-FACTORY=PASS","DB_SPANS=0"])
    run("provider-wire-oracle",[sys.executable,here/"verify_passage_wire.py",
        "openai",a.work/"provider-wire",schema],0,["TOTAL=22 PASS=22 FAIL=0"])
    run("provider-completion",[a.dotnet,provider,a.module,a.work/"provider-completion",schema,"completion"],0,
        ["TOTAL=38 PASS=38 FAIL=0 DB_SPANS=0"])
    run("provider-generic",[a.dotnet,provider,a.module,a.work/"provider-generic",schema,"generic"],0,
        ["P01-GENERIC-SCHEMA-PASSTHROUGH=PASS","P02-CALLER-OWNED-NATIVE-CLIENT=PASS"])
    print("T02_PRODUCT_ACCEPTANCE_PASS")
