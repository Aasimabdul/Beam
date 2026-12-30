import subprocess, time, urllib.request, sys, re

def adb(*a):
    return subprocess.run(["adb", *a], capture_output=True, text=True, errors="replace").stdout

def port():
    uid = re.search(r"(?:userId|appId)=(\d+)", adb("shell", "dumpsys", "package", "com.beam.app")).group(1)
    for line in adb("shell", "cat /proc/net/tcp6 /proc/net/tcp").splitlines():
        f = line.split()
        if len(f) > 7 and f[3] == "0A" and f[7] == uid:
            return int(f[1].split(":")[1], 16)

def soap(action, args=""):
    body = ('<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>'
            f'<u:{action} xmlns:u="urn:schemas-upnp-org:service:AVTransport:1"><InstanceID>0</InstanceID>{args}</u:{action}></s:Body></s:Envelope>')
    req = urllib.request.Request("http://127.0.0.1:8008/ctl/AVTransport", body.encode(),
        {"SOAPACTION": f'"urn:schemas-upnp-org:service:AVTransport:1#{action}"', "Content-Type": "text/xml"})
    return urllib.request.urlopen(req, timeout=10).read().decode()

def value(xml, tag):
    m = re.search(f"<{tag}>(.*?)</{tag}>", xml)
    return m.group(1) if m else "?"

variant = sys.argv[1]
adb("shell", "pm", "grant", "com.beam.app", "android.permission.POST_NOTIFICATIONS")
adb("shell", "appops", "set", "com.beam.app", "SYSTEM_ALERT_WINDOW", "allow")
adb("shell", "am", "start", "-n", "com.beam.app/.MainActivity")
time.sleep(12)
p = port()
print(variant, "port", p)
adb("forward", "tcp:8008", f"tcp:{p}")
for name in ["h264.mp4", "hevc.mkv"]:
    adb("logcat", "-c")
    soap("SetAVTransportURI", f"<CurrentURI>http://10.0.2.2:9000/{name}</CurrentURI><CurrentURIMetaData></CurrentURIMetaData>")
    soap("Play", "<Speed>1</Speed>")
    for t in (5, 20, 45):
        time.sleep(t - (0 if t == 5 else 5 if t == 20 else 20))
        print(f"::notice title={variant} {name} {t}s::state={value(soap('GetTransportInfo'), 'CurrentTransportState')} pos={value(soap('GetPositionInfo'), 'RelTime')} dur={value(soap('GetPositionInfo'), 'TrackDuration')}")
    with open(f"{variant}-{name}.png", "wb") as f:
        f.write(subprocess.run(["adb", "exec-out", "screencap", "-p"], capture_output=True).stdout)
    log = adb("logcat", "-d")
    keep = [l for l in log.splitlines() if re.search(r"AndroidRuntime|FATAL|libvlc|VLC|com\.beam|beam|MediaCodec|mediacodec", l)]
    print(f"===== {variant} {name} logcat =====")
    print("\n".join(keep[-150:]))
    brief = [l[31:] for l in keep if re.search(r" E |FATAL|Exception|error|failed", l)][:25]
    print(f"::warning title={variant} {name} log::" + "%0A".join(x.replace('%', '%25')[:160] for x in brief))
    soap("Stop")
    time.sleep(3)
