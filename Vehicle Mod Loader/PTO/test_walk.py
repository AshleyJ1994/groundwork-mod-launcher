
import ctypes as c
from pathlib import Path
from struct import pack_into,unpack_from

D=Path(__file__).parent
check=c.CDLL(str(D/"tipper_walk.dll")).TipperResolveWalk
check.argtypes=(c.c_void_p,c.c_float,c.c_float,c.c_float)
check.restype=None
sim=c.create_string_buffer(0x2a00)
trailer=c.create_string_buffer(0x238)
tip=c.create_string_buffer(b"runtime-aggregate-tipper-0")
stock=c.create_string_buffer(b"runtime-platform-trailer-0")
pack_into("<QQ",sim,0x29f0,c.addressof(trailer),1)
pack_into("<4f",trailer,0x178,0,0,0,1)
pack_into("<3f",trailer,0x188,-130,0,84)
def walk(a,b,phase=1,identifier=tip):
    pack_into("<QQ",trailer,0x48,c.addressof(identifier),len(identifier.value))
    pack_into("<3f",sim,0xff0,*b)
    check(c.addressof(sim),a[0],a[2],phase)
    return unpack_from("<3f",sim,0xff0)
assert -1.52 < walk((-132,0,85),(-130,0,85))[0]+130 < -1.49
assert 1.49 < walk((-128,0,85),(-130,0,85))[0]+130 < 1.52
assert 90.2 < walk((-130,0,91),(-130,0,86))[2] < 90.25
assert 80.02 < walk((-130,0,79),(-130,0,86))[2] < 80.05
assert 80.28 < walk((-130,1.55,80),(-130,1.55,86))[2] < 80.32
for side in (-1,1):
    x=-130+side*1.25
    assert 80.02 < walk((x,0,79),(x,0,86))[2] < 80.05
    assert 80.02 < walk((x,0,79),(x,0,86),phase=0)[2] < 80.05
    outside=-130+side*1.55
    assert walk((outside,0,79),(outside,0,82))==(c.c_float(outside).value,0,82)
assert walk((-130,0,79),(-130,0,82),identifier=stock)==(-130,0,82)
assert walk((-132,0,85),(-130,0,85),identifier=stock)==(-130,0,85)
assert walk((-132,5,85),(-130,5,85))==(-130,5,85)
assert walk((-132,0,91),(-130,0,91))==(-130,0,91)
assert -130.82 < walk((-132,0,85),(-130,0,85),phase=0)[0] < -130.79
pack_into("<4f",trailer,0x178,0,.70710678,0,.70710678)
assert 85.49 < walk((-130,0,86),(-130,0,84))[2] < 85.52
print("Passed: both rear corners, raised and lowered bumper, shut tailgate, side walls, stock isolation and clearances.")
