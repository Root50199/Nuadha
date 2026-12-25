# Independent Windows ETW to Linux TAP transport, Windows 10 x64.
import ctypes as c, struct, subprocess as sp, pathlib, time, threading, os, traceback, uuid, re
import sys,ipaddress
if not __debug__: raise RuntimeError('Optimized Python is unsupported')
mac,address=sys.argv[1:]
assert re.fullmatch('[0-9A-F]{2}(-[0-9A-F]{2}){5}',mac)
local=ipaddress.IPv4Address(address).packed
win=pathlib.Path(os.environ['SystemRoot'])/'System32'
import mmap
kernel=c.WinDLL('kernel32',use_last_error=True)
kernel.CreateEventW.restype=c.c_void_p
stop=c.c_void_p(kernel.CreateEventW(None,True,False,r'Local\NuadhaPacketFeedStop'))
if not stop.value or c.get_last_error()==183:sys.exit(2)
status=mmap.mmap(-1,2048,tagname=r'Local\NuadhaPacketFeedState')
def note(s):
    status[:]=s.encode('utf-8')[:2047].ljust(2048,b'\0')
def cmd(*args):
    return sp.check_output([str(win/'pktmon.exe'),*args],stderr=sp.STDOUT,creationflags=sp.CREATE_NO_WINDOW,timeout=10).decode(errors='replace')
def guest(*args):
    return [str(win/'wsl.exe'),'-d','Debian','-u','root','--exec',*args]
perl=r'''
use strict;
sub make_tap {
my $name=shift;
open(my $tap,"+<","/dev/net/tun") or die $!;
my $if=pack("a16 S x22",$name,0x1002);
ioctl($tap,0x400454ca,$if) or die $!;
open(my $v,">","/proc/sys/net/ipv6/conf/$name/disable_ipv6") or die $!;
print $v "1\n"; close($v);
system("ip","link","set","dev",$name,"arp","off","up")==0 or die;
return $tap;
}
my @taps=(make_tap("pktmon0"));
$|=1;print "ready\n";
sub take {
 my($n)=@_;my $p="";
 while(length($p)<$n){my $k=sysread(STDIN,$p,$n-length($p),length($p));exit unless $k}
 return $p
}
while(1){my ($channel,$len)=unpack("Cn",take(3));my $tap=$taps[$channel];my $buf=take($len);syswrite($tap,$buf)==$len or die $!}
'''
def matches_feed(info,filters,nic,address):
    # Only attach to a single matching flow capture. Never modify a borrowed session.
    components=re.search(r'Monitored Components:\s*(.*?)Packet Filters:',info,re.S)
    return bool(components and re.findall(r'(?m)^\s*(\d+)\s+\S+',components[1])==[nic]
        and re.search(r'Capture Type:\s*Flow packets only\s*Monitored Components:',info)
        and re.search(r'Logging mode:\s*Real-Time\s*$',info,re.M)
        and re.search(r'Logger name:\s*PktMon\s*$',info,re.M)
        and re.fullmatch(r'\s*Packet Filters:\s*#\s+Name\s+IP Address\s+-\s+-+\s+-+\s+1\s+MainUplink\s+'+re.escape(address)+r'\s*',filters))
def main():
    global count,err
    assert c.sizeof(c.c_void_p)==8,'Install 64-bit Python.'
    assert b'microsoft-standard-WSL2' in sp.check_output(guest('uname','-r')),'Debian must run under WSL 2.'
    assert sp.check_output(guest('cat','/proc/sys/net/ipv4/ip_forward')).strip()==b'0','Debian has IPv4 forwarding enabled. Disable forwarding in the capture guest before using the reader.'
    service=sp.check_output([str(win/'sc.exe'),'query','pktmon']).decode(errors='replace')
    owned='STOPPED' in service
    if owned:
        sp.check_call([str(win/'sc.exe'),'start','pktmon'],stdout=sp.DEVNULL)
    elif 'RUNNING' not in service:
        raise RuntimeError('Packet Monitor is changing state. Wait a few seconds and retry.')
    try:
        matches=re.findall(r'(?mi)^\s*(\d+)\s+'+mac+r'\s+',cmd('list'))
        assert len(matches)==1,'Choose an adapter with a unique Packet Monitor MAC'
        nic=matches[0]
        filters=cmd('filter','list')
        if owned:
            if not re.search(r'Packet Filters:\s+None\s*$',filters):
                raise RuntimeError('Packet Monitor already has filters. Check pktmon filter list.')
        elif not matches_feed(cmd('status'),filters,nic,address):
            raise RuntimeError('Packet Monitor is already in use with different settings. Check pktmon status. No changes made.')
        else:
            note('Reconnecting to existing Packet Monitor session')
        paths={}
        data=[0,0]
        flows={}
        direct={8085,11000,11001,11002,*range(11020,11026)}
        inner=direct|{8085}
        inside=[0,0]
        def game(frame):
            if local not in (frame[26:30],frame[30:34]):return
            sending=frame[26:30]==local
            proto=frame[23]
            offset=14+4*(frame[14]&15)
            if offset<34 or len(frame)<offset+8 or proto not in (6,17):return
            pair=struct.unpack_from('!HH',frame,offset)
            if proto==6 and len(frame)<offset+20:return
            head=offset+(8 if proto==17 else 4*(frame[offset+12]>>4))
            if head>len(frame):return
            body=frame[head:]
            remote=frame[30:34] if sending else frame[26:30]
            flow=(proto,remote,pair if sending else pair[::-1])
            now=time.monotonic()
            keep=proto==6 and (pair[1] if sending else pair[0]) in direct
            if not keep:
                # Recognize a tunnel by its inner game endpoint. Leave unwrapping to Airgetlam.
                i=body.find(b'\x45')
                while i!=-1 and i+40<=len(body):
                    if body[i+9]==6:
                        src,dst=struct.unpack_from('!HH',body,i+20)
                        total=int.from_bytes(body[i+2:i+4],'big')
                        hlen=20+(body[i+32]>>4)*4
                        if (dst if sending else src) in inner and total>=hlen>=40 and body[i+12]==10 and body[i+16]==10:
                            keep=True
                            if total>hlen:inside[int(sending)]+=1
                            break
                    i=body.find(b'\x45',i+1)
                if not keep and proto==6 and len(body)>38 and body[0]==1 and body[4]==5 and 1<=body[33]<=8:
                    pos=34+body[33]
                    keep=body[pos:pos+2] in (b'\x05\x23',b'\x09\x23')
                if not keep and now-flows.get(flow,-1000)>90:return
                if len(flows)>=128:flows.clear()
                flows[flow]=now
            if body:data[int(sending)]+=1
            return sending
        counts=[0]
        tap=sp.Popen(guest('perl','-e',perl),stdin=sp.PIPE,stdout=sp.PIPE,stderr=None,bufsize=0)
        try:
            assert tap.stdout.readline().strip()==b'ready','TAP failed'
            if owned:cmd('filter','add','MainUplink','-i',address)
            try:
                log=None if not owned else sp.Popen([str(win/'pktmon.exe'),'start','--capture','--comp',nic,'--type','flow','--pkt-size','0','--log-mode','real-time'],stdout=sp.DEVNULL,stderr=sp.DEVNULL,creationflags=sp.CREATE_NO_WINDOW)
                try:
                    etw=c.WinDLL('advapi32',use_last_error=True)
                    etw.OpenTraceW.restype=c.c_uint64
                    provider=uuid.UUID('4d4f80d9-c8bd-4d73-bb5b-19c90402c5ac').bytes_le
                    count=0;err='';events={}
                    @c.WINFUNCTYPE(None,c.c_void_p)
                    def event(rec):
                        global count,err
                        try:
                            eid=c.c_uint16.from_address(rec+40).value
                            events[eid]=events.get(eid,0)+1
                            if eid not in (160,240) or c.string_at(rec+24,16)!=provider:return
                            n=c.c_uint16.from_address(rec+86).value
                            if n<88:return
                            b=c.string_at(c.c_void_p.from_address(rec+96).value,n)
                            events['meta']=(n,struct.unpack_from('<H',b,16)[0],struct.unpack_from('<H',b,32)[0],b[46:48].hex())
                            size=struct.unpack_from('<H',b,32)[0]
                            if size!=n-34:return
                            component=struct.unpack_from('<H',b,16)[0]
                            frame=b[34:]
                            if frame[12:14]!=b'\x08\x00':return
                            pair=struct.unpack_from('!HH',frame,14+(frame[14]&15)*4)
                            if component==int(nic):
                                sending=game(frame)
                                if sending is None:return
                                path=(component,struct.unpack_from('<H',b,18)[0],sending,frame[23])
                                paths[path]=paths.get(path,0)+1
                                channel=0
                            else:return
                            tap.stdin.write(struct.pack('!BH',channel,size)+frame)
                            counts[channel]+=1
                            count+=1
                        except Exception as e:err=str(e)
                    name=c.create_unicode_buffer('PktMon')
                    # EVENT_TRACE_LOGFILEW layout from the x64 Windows SDK.
                    for _ in range(50):
                        time.sleep(.2)
                        assert log is None or log.poll() is None,'Packet Monitor exited'
                        cfg=c.create_string_buffer(448)
                        struct.pack_into('<Q',cfg,8,c.addressof(name))
                        struct.pack_into('<I',cfg,28,0x10000100)
                        struct.pack_into('<Q',cfg,424,c.cast(event,c.c_void_p).value)
                        handle=c.c_uint64(etw.OpenTraceW(cfg))
                        if handle.value!=2**64-1:break
                    else:raise RuntimeError(c.get_last_error())
                    results=[]
                    def read():
                        results.append(etw.ProcessTrace(c.byref(handle),1,None,None))
                    reader=threading.Thread(target=read,daemon=True)
                    reader.start()
                    # ETW real-time buffers can take two flush intervals to arrive.
                    props=c.create_string_buffer(4096)
                    next_status=0
                    flush_error=0
                    try:
                        while True:
                            if kernel.WaitForSingleObject(stop,0)==0:break
                            now=time.monotonic()
                            if now >= next_status:
                                assert not err,err
                                assert reader.is_alive(),str(results)
                                assert (log is None or log.poll() is None) and tap.poll() is None,'pipe closed'
                                next_status=now+2
                                note(('Flush error '+str(flush_error) if flush_error else ('Running' if owned else 'Running (attached)'))+' | Frames '+str(count)+' | In / out '+str(data)+' | Tunnel '+str(inside))
                            if reader.is_alive():
                                c.memset(props,0,len(props))
                                struct.pack_into('<I',props,0,len(props))
                                flush_error=etw.ControlTraceW(c.c_uint64(0),name,props,3) # EVENT_TRACE_CONTROL_FLUSH
                            time.sleep(.001 if not flush_error else .1)
                    finally:etw.CloseTrace(handle)
                finally:
                    if log is not None and log.poll() is None:
                        cmd('stop');log.wait(timeout=10)
            finally:
                if owned:cmd('filter','remove')
        finally:
            tap.stdin.close();tap.wait(timeout=5)
    finally:
        if owned:cmd('unload')
    note('stopped')
note('Starting')
try:main()
except Exception as ex:
    detail=str(ex) or type(ex).__name__
    if isinstance(ex,sp.CalledProcessError) and ex.output:
        detail+=' '+ex.output.decode(errors='replace').strip()
    note('Reader failed: '+detail+' (line '+str(traceback.extract_tb(ex.__traceback__)[-1].lineno)+')')
    time.sleep(4)
    sys.exit(1)