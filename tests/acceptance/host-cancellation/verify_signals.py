"""POSIX-only independent Generic Host lifecycle signal gate.
Wait for the actual callback entry, not an arbitrary time delay.
The caller CTS remains uncancelled; ConsoleLifetime must deliver the signal.
"""
import argparse
import os
from pathlib import Path
import selectors
import signal
import subprocess
import time

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("--dotnet",required=True)
parser.add_argument("--probe",required=True)
parser.add_argument("--module",required=True)
parser.add_argument("--work",required=True,type=Path)
a=parser.parse_args()
assert os.name=="posix", "POSIX-only"
a.work.mkdir(exist_ok=False,parents=True)
for sig in (signal.SIGINT,signal.SIGTERM):
    name=sig.name
    args=[a.dotnet,a.probe,a.module,str(a.work/name),"signal"]
    p=subprocess.Popen(args,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE,start_new_session=True)
    observed=bytearray()
    sent=False
    try:
        with selectors.DefaultSelector() as selector:
            selector.register(p.stderr,selectors.EVENT_READ)
            deadline=time.monotonic()+15
            while b"RETRIEVAL_ENTERED\n" not in observed:
                remaining=deadline-time.monotonic()
                assert remaining>0, "callback entry deadline"
                ready=selector.select(remaining)
                assert ready, "callback entry deadline"
                block=os.read(p.stderr.fileno(),4096)
                assert block, "probe stopped before callback entry"
                observed.extend(block)
            assert p.poll() is None
            os.kill(p.pid,sig)
            sent=True
        out,err=p.communicate(timeout=15)
        observed.extend(err)
        (a.work/(name+".stdout")).write_bytes(out)
        (a.work/(name+".stderr")).write_bytes(observed)
        assert sent and p.returncode==0 and b"C08-HOST-STOP=PASS" in out
        assert observed.count(b"RETRIEVAL_ENTERED\n")==1
        print(name+"=PASS")
    finally:
        if p.poll() is None:
            p.kill()
            p.communicate(timeout=5)
print("POSIX_HOST_STOP_ACCEPTANCE_PASS")
