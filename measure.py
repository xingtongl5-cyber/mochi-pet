import subprocess,time,ctypes as c
p=subprocess.Popen(['dist/Mochi.exe'])
try:
 for i in range(3):
  time.sleep(4)
  buf=(c.c_ulonglong*11)()
  assert p.poll() is None
  assert c.windll.psapi.GetProcessMemoryInfo(c.c_void_p(int(p._handle)),buf,88)
  print('WS / private commit MiB',buf[2]/1048576,buf[9]/1048576)
  times=(c.c_ulonglong*4)()
  c.windll.kernel32.GetProcessTimes(c.c_void_p(int(p._handle)),*[c.byref(times,i*8) for i in range(4)])
  print("CPU seconds since launch", (times[2]+times[3])/1e7)
finally:p.terminate()
