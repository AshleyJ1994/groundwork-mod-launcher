import ctypes as c
from pathlib import Path
from struct import pack_into,unpack_from

stage=Path(__file__).parent
step=c.CDLL(str(stage/"tipper_bed.dll")).TipperStepBed
step.argtypes=(c.c_void_p,c.c_void_p,c.c_float,c.c_float)
step.restype=None
world=c.create_string_buffer(0x3200)
state=c.create_string_buffer(0x100)
trailer=c.create_string_buffer(0x238)
label=c.create_string_buffer(b"runtime-aggregate-tipper-0")
pack_into("<QQ",trailer,0x48,c.addressof(label),len(label.value))
pack_into("<4f",trailer,0x178,0,0,0,1)
pack_into("<3f",trailer,0x188,-130,0,84)
pack_into("<QQ",world,0x29f0,c.addressof(trailer),1)
positions=(c.c_float*9)(-130,1.62,85,-127.5,1.62,85,-130,1.62,87)
velocities=(c.c_float*9)(0,-2,0,0,-2,0,0,-2,0)
volumes=(c.c_float*3)(.02,.125,.25)
radii=(c.c_float*3)(.1,.1,.1)
phases=(c.c_ubyte*3)(0,0,1)
for offset,column in ((8,positions),(0x20,velocities),(0x50,volumes),(0x68,radii),(0x1d0,phases)):
    pack_into("<QQ",world,0x1e18+offset,c.addressof(column),3)

def tick(phase):
    step(world,state,phase,1/30)
    return unpack_from("<2fI",state,40)

def near(number,target):
    assert abs(number-target)<.00001,(number,target)

volume,discharged,settled=tick(1)
near(volume,.02)
near(discharged,0)
assert settled==1
near(positions[1],1.655)
near(positions[4],1.62)
assert list(velocities)==[0,0,0,0,-2,0,0,-2,0]

pack_into("<3f",trailer,0x188,-129,0,84)
near(tick(1)[0],.02)
near(positions[0],-129)
near(positions[3],-127.5)
near(tick(.65)[0],.02)
assert positions[1]>2.8 and positions[2]<84.9
near(tick(.3)[0],.02)
assert positions[1]>3.8
trailer[0]=b"\x01"
for _ in range(100):
    volume,discharged,settled=tick(.3)
    if discharged>.001:
        break
near(volume,0)
near(discharged,.02)
assert settled==0 and positions[2]<80.65 and velocities[2]<0
assert list(volumes)==[c.c_float(.02).value,.125,.25]
volume,discharged,settled=tick(1)
near(volume,0)
near(discharged,.02)
assert settled==0
print("Parcels stay on the floor through lift, slide down the raised bed and leave through the tailgate.")

c.memset(state,0,len(state))
positions[:]=[-129,1.17,85,-129,1.54,85,-129,1.54,85]
velocities[:]=[0,-12,0,0,-2,0,0,-2,0]
volumes[:]=[.07,.02,.08]
phases[:]=[0,0,0]
volume,_,settled=tick(1)
near(volume,.17)
assert settled==3
assert positions[1]>1.6 and positions[4]>positions[1] and positions[7]>positions[4]
raised=positions[7]
volume,_,settled=tick(.72)
near(volume,.17)
assert settled==3 and positions[7]>raised+.65
print("Fast parcels are caught below the floor contact and successive pours form visible layers.")

machine=c.create_string_buffer(0x620)
pack_into("<QQ",world,0x2e48,c.addressof(machine),1)
pack_into("<3f",machine,0x594,-125,0,88)
tick(1)
assert unpack_from("<I",state,200)[0]==1
world[0x100c]=b"\x01"
tick(1)
assert unpack_from("<I",state,200)[0]==0
world[0x100c]=b"\x00"
machine[0x616]=b"\x0a"
tick(1)
assert unpack_from("<I",state,200)[0]==0
machine[0x616]=b"\x00"
pack_into("<3f",machine,0x594,-50,0,88)
tick(1)
assert unpack_from("<I",state,200)[0]==0
print("The fill-only view follows a nearby excavator and hides on foot, in other vehicles and at a distance.")

c.memset(state,0,len(state))
number=64
positions=(c.c_float*(number*3))(*([-129,1.6,85]*number))
velocities=(c.c_float*(number*3))(*([0,-2,0]*number))
volumes=(c.c_float*number)(*([.25]*number))
radii=(c.c_float*number)(*([.1]*number))
phases=(c.c_ubyte*number)()
for offset,column in ((8,positions),(0x20,velocities),(0x50,volumes),(0x68,radii),(0x1d0,phases)):
    pack_into("<QQ",world,0x1e18+offset,c.addressof(column),number)
volume,_,settled=tick(1)
near(volume,15.5)
assert settled==62 and unpack_from("<I",state,204)[0]>=12
assert max(positions[2::3])-min(positions[2::3])>3.0
assert max(positions[0::3])-min(positions[0::3])>1.3
near(sum(volumes),16)
print("A full 15.5 m³ load spreads across the box and leaves the surplus in the native simulation.")

c.memset(state,0,len(state))
per_bucket=30
total_rows=per_bucket*3
positions=(c.c_float*(total_rows*3))(*([-129,1.59,85]*total_rows))
velocities=(c.c_float*(total_rows*3))(*([0,-2,0]*total_rows))
volumes=(c.c_float*total_rows)(*([.04]*total_rows))
radii=(c.c_float*total_rows)(*([.10]*total_rows))
phases=(c.c_ubyte*total_rows)()
depths=[]
footprints=[]
soil_heights=[]
for bucket in range(1,4):
    count=bucket*per_bucket
    for offset,column in ((8,positions),(0x20,velocities),(0x50,volumes),(0x68,radii),(0x1d0,phases)):
        pack_into("<QQ",world,0x1e18+offset,c.addressof(column),count)
    volume,_,settled=tick(1)
    near(volume,1.2*bucket)
    assert settled==count
    depths.append(sum(unpack_from("<30f",state,76)))
    footprints.append(unpack_from("<I",state,204)[0])
    soil_heights.append(unpack_from("<f",state,212)[0])
assert depths[0]<depths[1]<depths[2] and footprints[0]<footprints[-1]
near(depths[-1]*(2.29*8.84/30),3.6*1.75)
near(sum(volumes),3.6)
assert 1.555<soil_heights[0]<soil_heights[1]<soil_heights[2]
print("Three separate 1.2 m³ bucketfuls add visible layers and expand the footprint without adding cargo.")

near(tick(.72)[0],3.6)
assert unpack_from("<f",state,220)[0]<0
for _ in range(450):
    volume,discharged,_=tick(.3)
    if volume<.0001:
        break
near(volume,0)
near(discharged,3.6)
near(tick(1)[0],0)
near(unpack_from("<f",state,212)[0],1.416)
print("The layered load releases through the tailgate without duplicating the measured volume.")
