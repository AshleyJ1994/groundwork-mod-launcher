'''Build verified aggregate-tipper cargo additions into the 0.1.4.8 seed.'''
import math
from struct import pack, pack_into, unpack
from keystone import Ks, KS_ARCH_X86, KS_MODE_64
import pefile

from add_tipper_soil import HIDDEN_Y

WALK_SITE=0x73bdc56
STOCK=bytes.fromhex("488d86400f0000")
DECK_QUERY=0x78a0c00
DECK_CALLS=(0x73c05ab,0x73c0617)
BED_SITE=0x73a055e
SOLVER=0x7419280
STATE_OFFSET=0x80

def relative_call(site,target):
    return b"\xe8"+pack("<i",target-site-5)


def apply_walk(image, compiled):
    dll=pefile.PE(data=compiled)
    assert not getattr(dll,"DIRECTORY_ENTRY_IMPORT",None)
    assert not getattr(dll,"DIRECTORY_ENTRY_BASERELOC",None)
    exports={s.name:s.address for s in dll.DIRECTORY_ENTRY_EXPORT.symbols}
    routine=exports[b"TipperResolveWalk"]
    deck_probe=exports[b"TipperUseDeckProbe"]
    pe=pefile.PE(data=image,fast_load=True)
    tail=pe.sections[-1]
    slot=next(x for x in pe.sections if x.Name==b".ptodata")
    assert pe.get_data(WALK_SITE,len(STOCK))==STOCK
    assert tail.Name.rstrip(b"\0")==b".tipshop" and tail.Characteristics&0x20000000
    assert tail.PointerToRawData+tail.SizeOfRawData==len(image)
    content=bytearray(dll.get_memory_mapped_image())
    origin=tail.VirtualAddress+tail.SizeOfRawData
    code_origin=origin+len(content)
    registers=["rcx","rdx","r8","r9","r10","r11"]
    save_regs="\n".join(f"mov [rsp+{0x20+i*8}], {r}" for i,r in enumerate(registers))
    load_regs="\n".join(f"mov {r}, [rsp+{0x20+i*8}]" for i,r in enumerate(registers))
    save_sse="\n".join(f"movups [rsp+{0x50+16*i}], xmm{i}" for i in range(6))
    load_sse="\n".join(f"movups xmm{i}, [rsp+{0x50+16*i}]" for i in range(6))
    code=f"""
        pushfq
        sub rsp, 0xb8
        {save_regs}
        {save_sse}
        mov rcx,rsi
        movss xmm1, dword ptr [rbp+0x938]
        movss xmm2, dword ptr [rbp+0x93c]
        mov eax, 0x3f800000
        movd xmm3, eax
        cmp qword ptr [rsi+0x29f8], 1
        jne resolve
        lea rax, [rip+0x55555555]
        cmp qword ptr [rax+8], 0
        je resolve
        movss xmm3, dword ptr [rax]
    resolve:
        call {origin+routine}
        {load_sse}
        {load_regs}
        add rsp, 0xb8
        popfq
        lea rax, [rsi+0xf40]
        jmp {WALK_SITE+len(STOCK)}
    """
    stub=bytearray(Ks(KS_ARCH_X86,KS_MODE_64).asm(code,code_origin)[0])
    mark=pack("<I",0x55555555)
    assert stub.count(mark)==1
    at=stub.index(mark)
    pack_into("<i",stub,at,slot.VirtualAddress-code_origin-at-4)
    content.extend(stub)
    deck_origin=origin+len(content)
    deck_code=f"""
        sub rsp, 0x58
        mov [rsp+0x20], rcx
        movaps [rsp+0x30], xmm1
        movaps [rsp+0x40], xmm2
        call {origin+deck_probe}
        test eax,eax
        jz no_deck
        mov rcx, [rsp+0x20]
        movaps xmm1, [rsp+0x30]
        movaps xmm2, [rsp+0x40]
        add rsp, 0x58
        jmp {DECK_QUERY}
    no_deck:
        add rsp, 0x58
        xor eax,eax
        ret
    """
    content.extend(Ks(KS_ARCH_X86,KS_MODE_64).asm(deck_code,deck_origin)[0])
    for site in DECK_CALLS:
        assert pe.get_data(site,5)==relative_call(site,DECK_QUERY)
        at=pe.get_offset_from_rva(site)
        image[at:at+5]=relative_call(site,deck_origin)
    at=pe.get_offset_from_rva(WALK_SITE)
    image[at:at+len(STOCK)]=(b"\xe9"+pack("<i",code_origin-WALK_SITE-5)).ljust(len(STOCK),b"\x90")
    raw=(tail.SizeOfRawData+len(content)+511)&-512
    end=(tail.VirtualAddress+raw+4095)&-4096
    pack_into("<I",image,tail.get_field_absolute_offset("Misc_VirtualSize"),raw)
    pack_into("<I",image,tail.get_field_absolute_offset("SizeOfRawData"),raw)
    pack_into("<I",image,pe.OPTIONAL_HEADER.get_field_absolute_offset("SizeOfImage"),end)
    image.extend(content.ljust(raw-tail.SizeOfRawData,b"\0"))

def patch_sequential_ram(pe, patch, asm):
    ram = next(s.VirtualAddress for s in pe.sections if s.Name.rstrip(b"\0") == b".ram")
    site, sequence = ram + 0x12f, ram + 0x1a0
    branch = b"\xe9" + pack("<i", sequence-site-5) + b"\x90"
    if pe.get_data(site, len(branch)) == branch:
        return
    count = 7
    stroke = 1.2878773586700893
    patch(ram + 0x85c, pack(f"<{count}f", *(index/(count-1) for index in range(count))),
          pack(f"<{count}f", *(index*stroke for index in range(count))))
    body = bytes(asm.asm(f"""
        maxss xmm3, xmm5
        minss xmm3, dword ptr [rax+rdx*4+0x5c]
        jmp {ram+0x135}
    """, sequence)[0])
    patch(sequence, bytes(len(body)), body)
    patch(site, bytes.fromhex("f30f595c905c"), branch)


def apply_bed(exe, compiled, pto_dll):
    pe=pefile.PE(data=exe,fast_load=True)
    tail=pe.sections[-1]
    phase=next(s for s in pe.sections if s.Name==b".ptodata")
    assert tail.Name.rstrip(b"\0")==b".tipshop"
    assert tail.PointerToRawData+tail.SizeOfRawData==len(exe)
    assert phase.Misc_VirtualSize==0x40 and phase.SizeOfRawData>=0x180
    assert pe.get_data(BED_SITE,5)==b"\xe8"+pack("<i",SOLVER-BED_SITE-5)
    state=phase.VirtualAddress+STATE_OFFSET
    assert not any(pe.get_data(state,0x100))
    dll=pefile.PE(data=compiled)
    assert not getattr(dll,"DIRECTORY_ENTRY_IMPORT",None)
    assert not getattr(dll,"DIRECTORY_ENTRY_BASERELOC",None)
    content=bytearray(dll.get_memory_mapped_image())
    origin=tail.VirtualAddress+tail.SizeOfRawData
    wrapper=origin+len(content)
    routine=origin+next(item.address for item in dll.DIRECTORY_ENTRY_EXPORT.symbols
                        if item.name==b"TipperStepBed")
    code=f"""
        sub rsp, 0x68
        mov [rsp+0x20], rdx
        movss [rsp+0x28], xmm2
        call {SOLVER}
        mov [rsp+0x30], rax
        movups [rsp+0x40], xmm0
        mov rcx, [rsp+0x20]
        lea rdx, [rip+0x11111111]
        mov eax, 0x3f800000
        lea r10, [rip+0x22222222]
        cmp qword ptr [r10+8], 0
        je bed
        mov eax, dword ptr [r10]
    bed:
        movd xmm2, eax
        movss xmm3, [rsp+0x28]
        call {routine}
        mov rax, [rsp+0x30]
        movups xmm0, [rsp+0x40]
        add rsp, 0x68
        ret
    """
    stub=bytearray(Ks(KS_ARCH_X86,KS_MODE_64).asm(code,wrapper)[0])
    for key,target in ((0x11111111,state),(0x22222222,phase.VirtualAddress)):
        marker=pack("<I",key)
        assert stub.count(marker)==1
        offset=stub.index(marker)
        pack_into("<i",stub,offset,target-wrapper-offset-4)
    content.extend(stub)

    def patch(at,before,after):
        assert len(before)==len(after) and pe.get_data(at,len(before))==before,hex(at)
        offset=pe.get_offset_from_rva(at)
        assert exe[offset:offset+len(before)]==before,hex(at)
        exe[offset:offset+len(before)]=after

    assembler=Ks(KS_ARCH_X86,KS_MODE_64)
    patch_sequential_ram(pe,patch,assembler)
    panel=next(s.VirtualAddress for s in pe.sections if s.Name==b".ptocode")
    cargo_wrapper=origin+len(content)
    cargo_code=f"""
        movss xmm0, dword ptr [rsi+0x1e4]
        lea rdx, [rip+0x11111111]
        mov r10d, 0xbf800000
        movd xmm2, r10d
        xor r9d,r9d
        cmp qword ptr [rsi+0x50], 26
        jne done
        mov r11, qword ptr [rsi+0x48]
        test r11,r11
        je done
        mov r10, 0x2d656d69746e7572
        cmp qword ptr [r11],r10
        jne done
        mov r10, 0x7461676572676761
        cmp qword ptr [r11+8],r10
        jne done
        mov r10, 0x7265707069742d65
        cmp qword ptr [r11+16],r10
        jne done
        cmp word ptr [r11+24],0x302d
        jne done
        lea r10,[rip+0x22222222]
        cmp dword ptr [r10+36],1
        jne done
        movss xmm2,dword ptr [r10+40]
        mov r9d,dword ptr [r10+200]
    done:
        jmp {panel+0x8c}
    """
    panel_stub=bytearray(assembler.asm(cargo_code,cargo_wrapper)[0])
    for key,target in ((0x11111111,phase.VirtualAddress+0x10),(0x22222222,state)):
        marker=pack("<I",key)
        assert panel_stub.count(marker)==1
        offset=panel_stub.index(marker)
        pack_into("<i",panel_stub,offset,target-cargo_wrapper-offset-4)
    content.extend(panel_stub)
    export=b"GroundworkTipperPhaseWithCargoView"
    plugin=pefile.PE(data=pto_dll,fast_load=True)
    plugin.parse_data_directories(directories=[0])
    assert export in {item.name for item in plugin.DIRECTORY_ENTRY_EXPORT.symbols}
    export_at=origin+len(content)
    content.extend(export+b"\0")
    ram=next(s.VirtualAddress for s in pe.sections if s.Name.rstrip(b"\0")==b".ram")
    soil_wrapper=origin+len(content)
    hidden_bits=unpack("<I",pack("<f",HIDDEN_Y))[0]
    soil_code=f"""
        cmp edx,7
        jne {ram+0x179}
        lea r10,[rip+0x33333333]
        inc dword ptr [r10+236]
        cmp dword ptr [r10+36],1
        jne hidden
        cmp qword ptr [rsi+0x50],26
        jne hidden
        mov rax,qword ptr [rsi+0x48]
        test rax,rax
        je hidden
        cmp word ptr [rax+24],0x302d
        jne hidden
        mov eax,dword ptr [r10+212]
        mov dword ptr [r10+240],eax
        movq xmm6,qword ptr [r10+208]
        movss xmm9,dword ptr [r10+216]
        movups xmm12,[r10+220]
        jmp done
    hidden:
        mov eax,{hidden_bits}
        movd xmm6,eax
        pslldq xmm6,4
        xorps xmm9,xmm9
        mov eax,0x3f800000
        movd xmm12,eax
        pslldq xmm12,12
    done:
        pop r10
        pop rdx
        pop rcx
        pop rax
        mov r8,qword ptr [rsp+0x38]
        jmp 0x3f682e7
    """
    soil_stub=bytearray(assembler.asm(soil_code,soil_wrapper)[0])
    marker=soil_stub.index(pack("<I",0x33333333))
    pack_into("<i",soil_stub,marker,state-soil_wrapper-marker-4)
    content.extend(soil_stub)
    soil_site=ram+0x4f
    patch(soil_site,bytes.fromhex("0f8724010000"),b"\x0f\x87"+pack("<i",soil_wrapper-soil_site-6))
    load_name=panel+0x64
    old=pe.get_data(load_name,7)
    assert old[:3]==b"\x48\x8d\x15"
    old_name=load_name+7+unpack("<i",old[3:])[0]
    old_export=b"GroundworkTipperPhaseWithEngine\0"
    assert pe.get_data(old_name,len(old_export))==old_export
    patch(load_name,old,old[:3]+pack("<i",export_at-load_name-7))
    call_at=panel+0x7d
    code_before=bytes.fromhex("f30f1086e4010000488d15840f0000")
    patch(call_at,code_before,(b"\xe9"+pack("<i",cargo_wrapper-call_at-5)).ljust(len(code_before),b"\x90"))
    patch(BED_SITE,b"\xe8"+pack("<i",SOLVER-BED_SITE-5),b"\xe8"+pack("<i",wrapper-BED_SITE-5))
    size=(tail.SizeOfRawData+len(content)+511)&-512
    pack_into("<I",exe,phase.get_field_absolute_offset("Misc_VirtualSize"),0x180)
    pack_into("<I",exe,tail.get_field_absolute_offset("Misc_VirtualSize"),size)
    pack_into("<I",exe,tail.get_field_absolute_offset("SizeOfRawData"),size)
    pack_into("<I",exe,pe.OPTIONAL_HEADER.get_field_absolute_offset("SizeOfImage"),
              (tail.VirtualAddress+size+4095)&-4096)
    exe.extend(content.ljust(size-tail.SizeOfRawData,b"\0"))
