using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Overlay
{
    // Stop can arrive before the worker starts, while opening, or during the blocking pump.
    internal sealed class FpsMonitorLifetime(Action release)
    {
        private const int Opening = 1, Running = 2, Stopped = 3;
        private int state;
        internal void Run(Func<Action> open)
        {
            if (Interlocked.CompareExchange(ref state, Opening, 0) != 0) return;
            bool published = false;
            try
            {
                var pump = open();
                published = Interlocked.CompareExchange(ref state, Running, Opening) == Opening;
                if (published) pump();
            }
            finally
            {
                // An early stop leaves cleanup to the opener, even after partial initialization.
                if (Interlocked.Exchange(ref state, Stopped) == Running || !published) release();
            }
        }
        internal void Stop()
        {
            if (Interlocked.Exchange(ref state, Stopped) == Running) release();
        }
    }

    public sealed class EtwFpsMonitor : IDisposable
    {
        private const uint ERROR_SUCCESS = 0;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint EVENT_CONTROL_CODE_DISABLE_PROVIDER = 0;
        private const uint EVENT_TRACE_CONTROL_FLUSH = 3; // ControlTrace code — deliver buffers now
        private const byte TRACE_LEVEL_INFORMATION = 4;
        private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        private const uint PROCESS_TRACE_MODE_RAW_TIMESTAMP = 0x00001000; // EventHeader.TimeStamp = raw QPC ticks
        private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;

        // Win10 dxgkrnl has no Present_Info — count DXGI presents + kernel flips instead
        private static readonly bool IsWin10 = Environment.OSVersion.Version.Build < 22000;

        // Microsoft-Windows-DxgKrnl provider — kernel present path shared by every graphics API
        private static readonly Guid DxgKrnlProviderId = IsWin10
            ? new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9")
            : new("802EC45A-1E99-4B83-9920-87C98277BA9D");
        private static readonly Guid FlipProviderId =
            new("802EC45A-1E99-4B83-9920-87C98277BA9D");

        // DxgKrnl Present_Info — kernel D3DKMTPresent, once per frame for every present path
        private static readonly ushort EVENT_DXGKRNL_PRESENT_INFO = (ushort)(IsWin10 ? 42 : 184);

        // Keyword bit carrying Present_Info — keeps high-volume kernel GPU events out
        private static readonly ulong DXGKRNL_KEYWORD_PRESENT = IsWin10 ? 0UL : 0x0000000008000000UL;

        // Kernel-side event-id filter — only Present_Info is delivered to the session.
        // (EVENT_FILTER_TYPE_PID is ignored by kernel-mode providers — PID is matched in the callback.)
        private const uint EVENT_FILTER_TYPE_EVENT_ID        = 0x80000200;
        private const uint ENABLE_TRACE_PARAMETERS_VERSION_2 = 2;

        private readonly string SessionName = $"WinXotic-FPS-{Environment.ProcessId}-{Guid.NewGuid():N}";
        private readonly FpsMonitorLifetime lifetime;
        public EtwFpsMonitor() => lifetime = new(Release);

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public ulong TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)]
            public string LoggerName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)]
            public string LogFileName;
        }

        // Truncated to EventHeader — the callback reads the record in place and needs nothing past it
        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_RECORD
        {
            public EVENT_HEADER EventHeader;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_HEADER
        {
            public ushort Size;
            public ushort HeaderType;
            public ushort Flags;
            public ushort EventProperty;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp; // raw QPC ticks when PROCESS_TRACE_MODE_RAW_TIMESTAMP is set
            public Guid ProviderId;
            public ushort Id;
            public byte Version;
            public byte Channel;
            public byte Level;
            public byte Opcode;
            public ushort Task;
            public ulong Keyword;
            public uint KernelTime;
            public uint UserTime;
            public Guid ActivityId;
        }

        // Ptr is ULONGLONG in Windows headers (8 bytes on every architecture), not a pointer
        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_FILTER_DESCRIPTOR
        {
            public ulong Ptr;
            public uint  Size;
            public uint  Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ENABLE_TRACE_PARAMETERS
        {
            public uint   Version;
            public uint   EnableProperty;
            public uint   ControlFlags;
            public Guid   SourceId;
            public IntPtr EnableFilterDesc;
            public uint   FilterDescCount;
        }

        // Explicit layout at native x64 offsets — raw IntPtrs keep the marshaler out
        [StructLayout(LayoutKind.Explicit, Size = 448)]
        private struct EVENT_TRACE_LOGFILE
        {
            [FieldOffset(8)] public IntPtr LoggerName;           // LPWSTR — set via Marshal.StringToHGlobalUni
            [FieldOffset(28)] public uint ProcessTraceMode;
            [FieldOffset(400)] public IntPtr BufferCallback;       // unused, zero
            [FieldOffset(424)] public IntPtr EventRecordCallback;  // set via Marshal.GetFunctionPointerForDelegate
            [FieldOffset(440)] public IntPtr Context;              // unused, zero
        }

        // Callback delegate — must match PEVENT_RECORD_CALLBACK signature exactly
        private delegate void EventRecordCallback([In] ref EVENT_RECORD eventRecord);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint StartTrace(out long sessionHandle,
            string sessionName, ref EVENT_TRACE_PROPERTIES properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint StopTrace(long sessionHandle,
            string? sessionName, ref EVENT_TRACE_PROPERTIES properties);

        // EVENT_TRACE_CONTROL_FLUSH → deliver buffered events now, not on the kernel's ~1 s timer.
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ControlTrace(long sessionHandle,
            string? sessionName, ref EVENT_TRACE_PROPERTIES properties, uint controlCode);

        [DllImport("advapi32.dll")]
        private static extern uint EnableTraceEx2(long sessionHandle,
            in Guid providerId, uint controlCode, byte level,
            ulong matchAnyKeyword, ulong matchAllKeyword,
            uint timeout, IntPtr enableParameters);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern long OpenTrace(ref EVENT_TRACE_LOGFILE logfile);

        [DllImport("advapi32.dll")]
        private static extern uint ProcessTrace(long[] handles, uint count,
            IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        private static extern uint CloseTrace(long traceHandle);

        private long _sessionHandle;
        private long _traceHandle;

        private const int FlushIntervalMs = 200; // flush cadence while a game renders
        private const int MinFlushFps = 10;      // below this fps = idle/browsing, flush only 1×/s
        private System.Threading.Timer? _flushTimer;
        private long _lastFlushTick;             // ≥1 s flush floor
        private volatile int _targetPid = -1;
        private volatile bool _dxgiActiveForCurrentPid;

        // Rolling window of EventHeader.TimeStamp (kernel QPC at Present time) — ETW delivers
        // events in batches, so callback-time timestamps would collapse to fps = N/~0.
        private const int RollingWindowSize = 360; // frames — holds a full 1 s window up to 360 fps
        private readonly long[] _frameTimes = new long[RollingWindowSize];
        private volatile int _frameHead = 0;    // next write slot — read by overlay tick thread
        private volatile int _framesFilled = 0; // valid entries (capped at RollingWindowSize)

        private EventRecordCallback? _callbackRef; // keep delegate alive — prevents GC collection

        /// Foreground PID to count; 0 = no target, provider paused, overlay shows "--"
        public int TargetPid
        {
            get => _targetPid;
            set
            {
                if (_targetPid == value) return;
                bool wasPaused = _targetPid == 0;
                _targetPid = value;
                _frameHead = 0;
                _framesFilled = 0;
                _dxgiActiveForCurrentPid = false;
                if (_sessionHandle == 0) return;
                if (value == 0)
                    EnableTraceEx2(_sessionHandle, DxgKrnlProviderId, EVENT_CONTROL_CODE_DISABLE_PROVIDER, 0, 0, 0, 0, IntPtr.Zero);
                else if (wasPaused)
                    EnableProvider();
            }
        }

        // ETW copies the filter buffers internally — they're freed immediately in the finally.
        private void EnableProvider()
        {
            if (IsWin10)
                EnableTraceEx2(_sessionHandle, FlipProviderId, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0x0000040000000000UL, 0, 0, IntPtr.Zero);

            IntPtr desc       = Marshal.AllocHGlobal(Marshal.SizeOf<EVENT_FILTER_DESCRIPTOR>());
            IntPtr eventIdBuf = Marshal.AllocHGlobal(8);
            IntPtr paramsPtr  = Marshal.AllocHGlobal(Marshal.SizeOf<ENABLE_TRACE_PARAMETERS>());

            try
            {
                // EVENT_FILTER_EVENT_ID: BOOLEAN FilterIn; UCHAR Reserved; USHORT Count;
                // USHORT Events[Count]. For Count=1 the descriptor is 6 bytes.
                Marshal.WriteByte (eventIdBuf, 0, 1);                                    // FilterIn = true
                Marshal.WriteByte (eventIdBuf, 1, 0);                                    // Reserved
                Marshal.WriteInt16(eventIdBuf, 2, 1);                                    // Count = 1
                Marshal.WriteInt16(eventIdBuf, 4, (short)EVENT_DXGKRNL_PRESENT_INFO);    // Events[0]

                Marshal.StructureToPtr(new EVENT_FILTER_DESCRIPTOR
                {
                    Ptr  = (ulong)eventIdBuf.ToInt64(),
                    Size = 6,
                    Type = EVENT_FILTER_TYPE_EVENT_ID,
                }, desc, false);

                Marshal.StructureToPtr(new ENABLE_TRACE_PARAMETERS
                {
                    Version          = ENABLE_TRACE_PARAMETERS_VERSION_2,
                    EnableFilterDesc = desc,
                    FilterDescCount  = 1,
                }, paramsPtr, false);

                uint hr = EnableTraceEx2(_sessionHandle, DxgKrnlProviderId,
                    EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, DXGKRNL_KEYWORD_PRESENT, 0, 0, paramsPtr);
                if (hr != ERROR_SUCCESS)
                {
                    Logger.WriteLine($"EnableTraceEx2 (filter) failed: 0x{hr:X}");
                    // Fall back to unfiltered enable — the callback filters by event id anyway
                    EnableTraceEx2(_sessionHandle, DxgKrnlProviderId,
                        EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                        TRACE_LEVEL_INFORMATION, DXGKRNL_KEYWORD_PRESENT, 0, 0, IntPtr.Zero);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(paramsPtr);
                Marshal.FreeHGlobal(eventIdBuf);
                Marshal.FreeHGlobal(desc);
            }
        }

        /// Starts the ETW session. Blocks the calling thread — always run via Task.Run. Requires admin.
        public void Start(int targetPid = -1) => lifetime.Run(() =>
        {
            if (targetPid != -1) TargetPid = targetPid;
            return Open();
        });

        private Action Open()
        {
            var props = BuildSessionProperties();
            uint hr = StartTrace(out long session, SessionName, ref props);
            if (hr != ERROR_SUCCESS)
                throw new InvalidOperationException($"StartTrace failed: 0x{hr:X}");
            _sessionHandle = session;

            // 2. Subscribe to DxgKrnl — Present_Info fires once per frame for every graphics API
            if (_targetPid != 0) EnableProvider();

            // 3. Open the real-time consumer. RAW_TIMESTAMP = EventHeader.TimeStamp in QPC ticks.
            _callbackRef = OnEventRecord;
            IntPtr loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);
            try
            {
                var logfile = new EVENT_TRACE_LOGFILE
                {
                    LoggerName = loggerNamePtr,
                    ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME |
                                       PROCESS_TRACE_MODE_EVENT_RECORD |
                                       PROCESS_TRACE_MODE_RAW_TIMESTAMP,
                    EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_callbackRef),
                };

                long trace = OpenTrace(ref logfile);
                if (trace == -1) throw new InvalidOperationException("OpenTrace failed.");
                _traceHandle = trace;
            }
            finally
            {
                // OpenTrace copies the name internally — safe to free immediately
                Marshal.FreeHGlobal(loggerNamePtr);
            }

            // 4. Force prompt delivery — kernel otherwise batches events to ~1×/s.
            _flushTimer = new System.Threading.Timer(_ => FlushSession(), null, FlushIntervalMs, FlushIntervalMs);

            // 5. Blocking pump — returns when CloseTrace() is called from Stop()/Dispose()
            long handle = _traceHandle;
            return () => ProcessTrace(new[] { handle }, 1, IntPtr.Zero, IntPtr.Zero);
        }

        public void Stop() => lifetime.Stop();

        private void Release()
        {
            _flushTimer?.Dispose();
            _flushTimer = null;
            long session = Interlocked.Exchange(ref _sessionHandle, 0);
            if (session != 0)
            {
                var props = BuildSessionProperties();
                StopTrace(session, null, ref props);
            }
            long trace = Interlocked.Exchange(ref _traceHandle, 0);
            if (trace != 0) CloseTrace(trace);
        }

        // Flush fast while a game renders, else once a second (the floor keeps the gate unstuck).
        private void FlushSession()
        {
            long session = Volatile.Read(ref _sessionHandle);
            if (session == 0) return;

            long now = Stopwatch.GetTimestamp();
            bool idleFlushDue = now - _lastFlushTick >= Stopwatch.Frequency; // ≥1 s since last flush
            if (SampleFps() < MinFlushFps && !idleFlushDue) return;

            _lastFlushTick = now;
            var props = BuildSessionProperties();
            ControlTrace(session, null, ref props, EVENT_TRACE_CONTROL_FLUSH);
        }

        public void Dispose() => Stop();

        private void OnEventRecord(ref EVENT_RECORD record)
        {
            bool flip = IsWin10 && record.EventHeader.ProviderId == FlipProviderId
                && record.EventHeader.Task == 14 && record.EventHeader.Opcode == 1; // DxgKrnl Flip_Start
            if (!flip && (record.EventHeader.ProviderId != DxgKrnlProviderId
                || record.EventHeader.Id != EVENT_DXGKRNL_PRESENT_INFO)) return;

            int targetPid = _targetPid;
            if (targetPid <= 0 || (int)record.EventHeader.ProcessId != targetPid) return;

            if (flip && _dxgiActiveForCurrentPid) return;
            if (IsWin10 && !flip) _dxgiActiveForCurrentPid = true;

            _frameTimes[_frameHead] = record.EventHeader.TimeStamp;
            _frameHead = (_frameHead + 1) % RollingWindowSize;
            if (_framesFilled < RollingWindowSize) _framesFilled++;
        }

        // FPS averaged over the last second of frames; 0 when nothing rendered in the last second.
        internal (float Fps, float P95, float P99, float Low) ReadPacing()
        {
            int filled = _framesFilled;
            int head = _frameHead;
            if (filled < 10) return default;
            long newest = _frameTimes[(head - 1 + RollingWindowSize) % RollingWindowSize];
            long freq = Stopwatch.Frequency;
            if (Stopwatch.GetTimestamp() - newest > freq) return default;
            Span<float> intervals = stackalloc float[RollingWindowSize];
            long last = newest;
            int count = 0;
            for (int i = 2; i <= filled; i++)
            {
                long tick = _frameTimes[(head - i + RollingWindowSize) % RollingWindowSize];
                if (newest - tick > freq || tick >= last) break;
                intervals[count++] = 1000f * (last - tick) / freq;
                last = tick;
            }
            if (count < 8 || newest - last < freq / 2) return default;
            intervals[..count].Sort();
            int slow = (count + 99) / 100;
            float sum = 0;
            for (int i = count - slow; i < count; i++) sum += intervals[i];
            return ((float)((double)count * freq / (newest - last)), intervals[(count * 95 - 1) / 100],
                intervals[(count * 99 - 1) / 100], sum > 0 ? 1000f * slow / sum : 0);
        }

        public double SampleFps()
        {
            int filled = _framesFilled;
            if (filled < 2) return 0;

            long freq = Stopwatch.Frequency; // same units as raw QPC ticks
            int head = _frameHead;
            long newest = _frameTimes[(head - 1 + RollingWindowSize) % RollingWindowSize];

            // No frame in the last seconds → not rendering; blank instead of showing a stale value.
            if (Stopwatch.GetTimestamp() - newest > 4 * freq) return 0;

            // Average over the last second of frames only.
            long cutoff = newest - freq;
            int count = 1;
            long oldest = newest;
            for (int i = 2; i <= filled; i++)
            {
                long t = _frameTimes[(head - i + RollingWindowSize) % RollingWindowSize];
                if (t < cutoff) break;
                oldest = t;
                count++;
            }

            double elapsed = (double)(newest - oldest) / freq;
            if (elapsed <= 0) return 0;
            return (count - 1) / elapsed;
        }

        private static EVENT_TRACE_PROPERTIES BuildSessionProperties() => new()
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = (uint)Marshal.SizeOf<EVENT_TRACE_PROPERTIES>(),
                Flags = WNODE_FLAG_TRACED_GUID,
                ClientContext = 1, // 1 = QPC — matches Stopwatch.GetTimestamp()/Frequency 
            },
            LogFileMode = 0x00000100, // EVENT_TRACE_REAL_TIME_MODE
            LogFileNameOffset = 0,
            LoggerNameOffset = (uint)Marshal.OffsetOf<EVENT_TRACE_PROPERTIES>(
                nameof(EVENT_TRACE_PROPERTIES.LoggerName)),
            // Flush drains buffers, so 64 KB base only needs to cover the ~1 s idle→game transition.
            BufferSize = 8,           // KB per buffer
            MinimumBuffers = 8,
            MaximumBuffers = 16,
        };
    }
}
