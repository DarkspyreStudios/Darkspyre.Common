# Local service contracts and lifecycle

`Darkspyre.LocalServices.Contracts` defines independent installation and subscriber interfaces, shared result/launch types,
service identities and typed control/business messages,
wire limits and lifecycle deadlines. It depends on the .NET libraries only. Protocol version 5 is
independent of the SDK/plugin version. `Darkspyre.LocalServices` contains the frame codec and the
subscriber registry, portable connector, handshake and immutable package-cache policy. The build-selected
platform assemblies own native files, transport and detached launch. Neither library
opens databases.

## Paired owner opening and startup evidence

An owner installation can require an exact service build with `ServiceRegistration.RequiredBuildDigest`. A joiner leaves
it null and reads the existing registration without installing a payload, changing preference or Model files, or collecting
cache entries. Stop authenticates the registered store/layout without the exact-build constraint, so the normal drain can
release a different payload before a new owner selects its pair. Immutable subscriber package contents retain the source;
cache pins remain launch/runtime leases, not a second durable version owner.

The catalog lock serializes preferred selection and opaque startup input in the separate private `startup-state.json`.
The owner publishes its copied input before changing preference. A newly launched process takes the family/store locks,
checks that its digest remains preferred and captures the input under the catalog lock. Completion clears only its matching
operation id. An absent input never means deletion, and `registration.json` receives no new field. Publication exposes an
authenticated transport; each service owns the gate from transport readiness to domain readiness.

Before spawn, the platform prepares `startup-<attempt-id>.log` with its private-file/no-follow policy. Standard input stays
detached; stdout and stderr append to that attempt's output on all three platforms. `IServicePlatform.WriteStartupFailureAsync`
uses one `ServiceStartupFiles` implementation through that platform's existing private filesystem. It validates start/attempt,
build and derived output identity before atomically publishing `startup-<attempt-id>.json`. Invalid/unparsed launch strings
supply no authority to write a summary. The service emits its safe stage/code/type/message and copied opaque owner evidence;
it does not put user rows, credentials or arbitrary exception messages in the summary. A summary-writing failure never
replaces the original failure, and an absent summary proves nothing about the store.

The connector reports the failed attempt it actually observed, including exit/output when no summary exists. It never
uses a prior unrelated attempt as the cause of a later launch. `runtime/attempts/<attemptId:N>.identity.json` records only
attempt/build/start and observed exit. Preparation and cleanup use the catalog lock. The actual native Completion alone
marks ExitObserved. Launch-budget completion, prelaunch exceptions and the backend's CompleteAsync never prove that
output is inactive. A failed observation leaves the identity unknown.

Cleanup removes successful ended output only without a valid typed failure. It retains the newest ended complete failure
pair by StartedUtc and AttemptId per digest before removing older confirmed-ended failures. Active, missing and malformed
identities remain untouched. A typed failure wins over a zero exit code. Each removed identity goes last, so partial cleanup
can retry. Cache/preferred/retained-slot absence grants no deletion authority; a kept payload's latest failure survives cache
collection. No public retirement signal, second store lease or retention-count setting owns these diagnostics.

`TryInspectStoppedStoreAsync` uses the existing family/store
ownership locks without launching, publishing discovery or selecting a package. Its consumer may inspect the returned store
path only during the lease; an active owner yields no lease.

`IServiceOwner` and `IServiceStoreInspection` read the same copied opaque `store/owner-state.json` through
`ReadStoreStateAsync`. Only the owner publishes it, through `PublishStoreStateAsync`. `ServiceStoreStateFiles` derives
that fixed destination and delegates to the existing native private-file reader and publisher. Publication flushes the
file, atomically replaces the destination and makes the directory replacement durable before acknowledging success.
Owned-state bytes have no discovery-size cap; existing untrusted discovery, registration and startup limits remain explicit
at their callers. Cancellation is checked before publication starts and never interrupts its replacement after that point.

`RemoveOwnerFolderAsync` removes only the exact registered owner root covered by a stopped inspection, through the existing
native `RemoveTree` implementation while the inspection retains its leases. The caller must suppress new subscriptions and
authorize that root as retired. No listing, missing payload or absent state entry authorizes deletion. The Windows stopped
inspection shares deletion on its directory and exclusive ownership-lock handles; normal ownership and package pins keep
their existing sharing. A repeated removal of that same absent root succeeds. This operation never selects another root.

Request deadline `ServiceProtocol.NoDeadlineMilliseconds` (0) has no deadline timer. Slot waiting, wire decoding and server
expiry retain that meaning through the complete request. Caller cancellation, subscription close, capability revocation,
drain and shutdown still apply. Positive deadlines are unchanged and negative deadlines are invalid. Only Search's prepared
opening and its import use 0. Transport connection setup retains its existing deadline and connector signature.

## Frames

A frame contains a four-byte unsigned little-endian length, a one-byte kind and a payload. The length counts
the kind byte and the payload, and is between 2 and 1,048,577 bytes, so a payload holds at most 1,048,576 bytes.
The codec validates it before allocating the payload. A clean EOF before a header returns null. A truncated
header or payload throws, and so does an unknown kind.

Kind 0 carries a UTF-8 JSON message. Unknown message kinds, unknown fields, missing constructor fields and
duplicate properties fail decoding. Enum values use camel-case strings.

Kind 1 carries one `BlobChunkMessage`. Its little-endian header is Epoch (16 bytes), RequestId (16),
TransferId (16), Sequence as a 32-bit integer, TotalBytes as a 64-bit integer, Final as one byte (0 or 1)
and, when Final is 1, the 32 raw SHA-256 bytes of the whole body. The header is 61 or 93 bytes. The raw chunk
bytes follow it. A chunk has no JSON form. Chunk data is limited to 1,048,483 bytes in either direction, so
one chunk fills one frame. Raw bytes avoid the base64 growth and parse of a JSON chunk.

`ServiceFrameCodec.WriteAsync` bounds serialization before sending the header. The connection owner must serialize writes and
must discard the connection after any failed or cancelled frame read/write. It must not retry a
partial frame. Chunk order, total transfer size, digest, epoch, context and message-state validation
belong to the connection/operation owner; decoding a frame does not grant admission or authority.

The connection owner serializes writes through `FrameGate`, one gate per connection with a queue for the frames that
start and stop a call and a queue for the frames that carry data. A connection still writes one frame at a time. When
the gate frees, a waiting frame that is not a `BlobChunkMessage` is written before a waiting chunk, whatever order they
arrived in. Both directions use it: the subscriber's outbound frames and the service's Accepted, result bodies and
Result. Without that order a Cancel meant to stop a call, and the request of a small call, waited behind other callers'
data for longer than the whole deadline, because a frame write waits as long as the peer takes to read it and one chunk
carries up to 1,048,483 bytes.

A chunk is not starved and there is no rule against it. A connection admits at most 32 requests, each of which writes at
most one request frame and one Cancel outbound and one Accepted and one Result inbound, so a chunk waits for at most
twice that many frames, each of at most one frame's bytes, plus one small frame per published invalidation.

A frame enters the gate under the same token its write runs under, so a frame still stops waiting when its connection
stops. The service's connection links its own stop into that wait, because breaking the transport cancels that stop
before the connection disposes the gate, and a gate entered under the caller's token alone would hold the closing write
and the teardown behind a stalled subscriber. Disposing the gate releases every waiter with `ObjectDisposedException`.

`AcceptedMessage` acknowledges admission, not commit. `OutcomeUnknown` distinguishes a lost or
uncertain mutation outcome from a confirmed failure. Authentication material is not part of these
message records. An error envelope, `ServiceError`, carries a code and a correlation ID and, when a service or callback
handler threw, a message: the exception's full type name in parentheses, a colon and its message. A handler keeps
secrets out of its exception messages. `ServiceProtocolException(ServiceError)` names the code and then that reason, and
the Search client's outcome-unknown `IOException` carries it too.

## Subscriber lifecycle

`SubscriberRegistry` owns admission and lease timestamps under one lock. A connection ID represents
an authenticated connection. It does not represent a project, worktree or worker. Each operation
returns the resulting state and removed identities. The connection owner must revoke the authority
of every identity in `RemovedSubscribers`, including removals returned by a rejected operation.

The states are Starting, Active, Draining and Exited. The first subscription must arrive within 15
seconds, counted from when the backend publishes its control host, which is when clients can subscribe. Control
readiness is not store readiness: a backend whose store takes long to open or convert, such as the PostgreSQL
service's cluster initialization or major-version conversion, publishes control first and reports its own store
state through its business operations, so a subscriber joins within the connect deadline and then waits for the
store without any generic deadline changing. A successful first subscription enters Active. A subscriber stays until its connection ends; no
timer removes a live subscriber. Duplicate subscriptions are refused. Another surviving subscriber keeps the
registry Active. The final removal enters Draining immediately. A new subscription cannot revive Draining or
Exited. Concurrent last-removal/admission calls serialize through the same lock.

The host must call `Tick` independently of business processing. The registry uses `TimeProvider`
monotonic timestamps. Tick reports a graceful-drain deadline after 10 seconds and a total shutdown
deadline after 15 seconds. It does not terminate processes or pretend cleanup completed. The host
calls `CompleteShutdown` after cleanup and retains OS/database ownership until that cleanup ends.
`BeginDrain` fences all subscribers when the backend cannot continue.

The connection's lifetime is the subscriber's to decide: it lasts as long as the subscriber holds it, and the
service never decides from time alone that a live subscriber is gone. On a local socket a subscriber process that
exits closes its connection, which the service reads as EOF.

## macOS ownership

`MacPrivateDirectory` opens an absolute path directly with `O_NOFOLLOW_ANY`, so a granted folder
is reached without opening an ungranted ancestor. A missing directory is created from the nearest
existing ancestor that opens the same way: each missing component is made mode 0700 and opened
from that retained descriptor without following a link, and nothing is created by opening `/`.
It rejects symlinks and traversal components, requires an owner-only leaf directory without
extended ACLs, and rejects nonlocal filesystems and known guest/network filesystem types. These
checks cannot detect a host-local directory exported by an unrelated VM-sharing configuration.

The macOS installer uses `HOME` when `Environment.GetFolderPath(UserProfile)` returns an empty
string in a constrained process. The detached launcher still requires a fully qualified home path
without traversal. This does not change the sandbox or any service-data path.

`MacFileLease` uses Darwin `flock` on a permanent private file. Creation uses an exclusive atomic
rename from a descriptor-relative private temporary file. It never truncates or replaces an existing
lock file. Contention returns null; filesystem and permission failures throw. Closing the lease
releases ownership but leaves the file and its inode in place. Regular files must have a single link.
Family/store acquisition order and database lifetime belong to the service owner, not the lease.

The AgenticTools test project contains focused framing, lifecycle and macOS ownership tests. A disposable
Python subprocess observes the same OS lease and exercises owner death without touching SQLite.

## macOS socket transport

`MacServiceOwner` acquires the family lease before the store lease. A losing family contender does
not create another store. An independently owned store raises `StoreInUseException` and releases the
new family lease. The hosting layer must close all database handles and peers before releasing the owner.

`MacServiceListener` publishes one epoch per owner lifetime. Discovery includes family, protocol,
store, build digest and layout. Its random 256-bit capability is in a separate 0600 file. Both files
are published atomically through descriptor-relative private temporary files. Endpoint names derive
from the epoch; discovery cannot supply arbitrary socket or capability paths. A new exclusive owner
can remove the previous epoch's published endpoint. The listener binds, and the client connects, by the socket's
file name `<epoch>.sock` from inside the runtime directory: `MacThreadDirectory.Run` sets the calling thread's own
working folder to the runtime directory's descriptor with `pthread_fchdir_np`, runs the bind or a blocking connect, and
resets the thread with `pthread_fchdir_np(-1)`. A runtime path longer than Darwin's 104-byte socket-path limit therefore
works, and other threads keep the process's working folder. The socket's mode is set through its full path, which has no
such limit. libSystem exports `pthread_fchdir_np`; no public SDK header declares it.

Server and client verify the peer OS user. Authentication sends the epoch and capability in a fixed
48-byte prelude, followed by bounded Hello/Welcome frames. Capability comparisons use constant-time
comparison; temporary secret buffers are cleared. Negotiation checks service, protocol, store and
build identity. The first handshake has a deadline and pending server handshakes have a fixed cap.
Discovery contains no capability value. OS-user authentication does not distinguish malicious code
already running unrestricted under that same user account.

`MacServiceClient` connects to an existing owner. Authentication returns a `ServicePeer`, not a
subscription or file permission. The caller must still admit the subscription and every operation.
Closing a listener cancels pending accepts and removes only its own published epoch while ownership
is held. Accepted peers belong to the hosting layer and are disposed separately.

## Detached launch

`MacDetachedLauncher` accepts a library-resolved installed executable specification, verifies its SHA256
and trusted regular-file permissions, and uses `posix_spawn` with a new session and close-on-exec by
default. It does not execute a shell or resolve an executable through PATH. Standard descriptors point
to `/dev/null`; the backend owns its diagnostic sink. The child starts in `/` with only explicit HOME,
TMPDIR, PATH and LANG values, and, for a launch whose arguments start `--family Memory`,
`DOTNET_DiagnosticPorts=<PluginData>/service/diag,nosuspend`, the .NET runtime's short diagnostic port beside the
scratch folder. Caller provider credentials, build variables and dynamic-loader overrides
are not inherited. `LinuxDetachedLauncher` adds one optional inherited value: the launching process's nonempty
`XDG_RUNTIME_DIR`, so a service that launches another service in turn, such as Search's detached backend starting
PostgreSQL, selects the same user runtime root that the application would (DSA-1307). An absent or empty value is
not invented, and no other variable is forwarded. Every existing service only inherits it; their own scratch paths,
arguments, package pins and protocol are unchanged. A pinned package launch adds only the cache identity, build digest and inherited
lease descriptor markers. Termination signals have default dispositions and an empty inherited mask.

The returned observation reports exit code or termination signal and reaps the child without owning
its lifetime. It exposes no Kill or Dispose operation. A launch-spec digest mismatch prevents execution.
Launch arguments are bounded and are trusted registration data, not model tool arguments.

## Immutable service packages

`ServicePackageCache` copies a complete manifest-verified payload into a content-addressed build
folder outside plugin-generation staging. The manifest binds the entry point, empty directories,
file sizes, executable flags and SHA256 digests. Paths must be normalized and root-relative without
symlinks or case aliases. Registration supplies the expected manifest digest; capturing an inventory
does not establish trust by itself.

Installation verifies the source, copies into a private `.install-<id>` sibling directory, verifies the copy, seals its directories
and executables to 0500 and data files to 0400, and publishes with an exclusive atomic rename in the same parent. A cross-parent rename requires
write permission on the moved directory on macOS, so staging shares the final build parent.
Payloads are independent copies, not hardlinks to plugin files. Existing builds are verified and
never repaired in place. An explicit collector removes abandoned staging under the catalog lease.
Windows creates each resource with its owner and protected DACL. Sealing and collection change only
the DACL. A sealed owner's right to change its DACL does not grant permission to rewrite ownership.
On Windows the executable flag marks `.exe` and `.dll` files, which seal to read-and-execute; other files seal to read.
The loader maps a native DLL as an image, so a read-only DLL fails the service's start with access denied.

The catalog lease serializes install, selection, pin acquisition and collection. A shared permanent
per-build lease pins a verified payload. Collection requires its exclusive counterpart and refuses
the preferred build. `ServiceInstaller` collects under the same catalog lease right after it selects the installing
build as preferred: every other build whose exclusive lease is free is removed, so the cache keeps the preferred build
and the builds that launches or running services pin. Lock files remain permanent after payload collection. A pin outlives the cache
object that created it. Preferred selection is atomic and only changes future launch selection.

A pinned Unix launch duplicates its lease into child descriptor 3 before exec. The macOS spawn action
explicitly clears close-on-exec on that destination, including when an adopted descriptor is already 3. The backend must call
`AdoptLaunchPinAsync` before discovery publication or storage access and retain the returned pin for
its lifetime. Adoption verifies the descriptor identity and complete cached payload, clears the
launch markers and marks the descriptor close-on-exec. Failure aborts startup; it never silently
acquires a replacement pin. The inherited descriptor protects the payload even if the launcher exits
before managed backend startup. Read-only modes and advisory leases coordinate cooperating clients;
they do not prevent unrestricted same-user code from modifying files.

Search uses these libraries for its production service and subscriber connections. Startup belongs to
the subscriber library. Harness Host has no service registration or launch responsibility.

`Darkspyre.LocalServices.TestBackend` is a disposable test executable. It adopts a launch pin, signals
readiness through its test coordination directory, and exits on release or a bounded timeout. The
Memory test project copies its build output for the cross-process package-retention test. It opens
no databases and is not a production backend or an installed feature.

## Live control connections

`ServiceControlHost` connects authenticated peers to one `SubscriberRegistry`. Subscribe/Ack establishes
admission. Wrong epochs, duplicate subscription and out-of-direction messages fail. EOF and Unsubscribe
revoke immediately. The host reports `Draining` when admission closes; it cannot revive that epoch. A
connection closes only when it ends: the subscriber closes or unsubscribes, a read or write fails, a frame
breaks the protocol, or the service drains. No timer closes a live connection. The host passes each ended
connection's id and reason to its `connectionEnded` callback, marking an unsubscribe or a drain as expected;
the Search service logs the others as errors. Failed or cancelled frame operations close the stream without
replay.

Both sides write one frame at a time, and a write waits as long as the other side takes to read it, so a busy
or slow peer, such as one carrying several sessions' large bodies at once, delays a Cancel or a result
without closing. Only the frame written as a connection closes has a deadline, `ServiceProtocol.ClosingWriteDeadline`
(five seconds): the subscriber's Unsubscribe and the service's Draining or refusal, so a peer that never reads
them cannot hold a close open.

`ServiceSubscription` owns the client peer after SubscribeAck and reads the service's frames concurrently with
its calls. Disposal sends Unsubscribe within the closing deadline, then closes and joins its receive loop. Its
`Closed` task reports the safe disconnect reason, with no code after the subscriber's own disposal, and
`CloseReason` says what closed it: the frame write that failed, the read that failed, the frame the service
refused, or the service ending the subscription. A call's cancellation or deadline sends a Cancel
and returns the service's answer for that call, as the request section below describes; it never closes
the subscription. A call the close interrupts returns OutcomeUnknown. A closed subscription stays
closed and refuses each later call with Unavailable before sending anything. It has no reconnect,
process-kill or business-replay operation: its owner opens a new subscription through the connector for
the next call, as `SearchClient` does.

Connections carry control messages, business requests, results, chunks, invalidations and callbacks. `ServiceControlHost`
does not open stores, release the family owner, dispose the listener, or mark domain cleanup complete.
Its `Draining` task lets the backend begin its own cleanup while ownership remains held. Database cleanup
is not implemented by these control components.

## Backend cleanup deadline

`ServiceProcessShutdown` runs only inside a standalone backend process. It attempts each named cleanup
stage even when an earlier stage throws, and returns completed stages and failures for backend diagnostics.
Its token requests cancellation after ten seconds. A dedicated watchdog thread exits the current process
with code 70 at the fifteen-second total deadline. The thread does not depend on a blocked cleanup stage
or a free thread-pool worker. Code 70 is abnormal shutdown, not successful cleanup.

The backend calls this coordinator immediately after admission drains and retains family/store/package
ownership through resource closure. The client application must never call this process-terminating API.
The test backend exercises a synchronously blocked cleanup stage with an accelerated test clock. That test
verifies abnormal process exit and OS release of the inherited package pin; it does not validate SQLite
closure or corruption recovery.

## Automatic connect and launch budget

`ServiceConnector` takes a trusted installed registration and a subscriber-library launch observer.
It authenticates and subscribes to an existing protocol/store/layout-compatible owner even when another
package is preferred. A store mismatch, authentication, permissions and malformed metadata fail closed.
Only transport loss before subscription returns and explicit Unavailable/ServiceDraining responses retry.
An IncompatibleProtocol answer (another family or protocol in discovery, a handshake or a layout mismatch) is
treated as no owner: the loop reserves and launches as usual. Discovery can outlive an owner that ran another
protocol, and the launched owner replaces it when it publishes. When the connect deadline passes and the last
answer was IncompatibleProtocol, the connector throws that error, not Unavailable, so a live owner of another
protocol is still reported. No business request is part of this loop. Cancellation never kills a backend or revokes another client.

When no owner is available, the connector reserves a launch, pins the preferred verified package and
spawns its registered arguments. The child inherits the pin. The observation callback must consume
completion, including launch-accounting failures; it does not acquire process-kill authority.

`ServiceLaunchBudget` serializes `launches.json` through permanent `launch.lock` in the private family
runtime directory. It probes `owner.lock` without waiting or stealing it. A pending reservation prevents
duplicate launches for the first-subscriber window. At most three failed/in-progress attempts fit in a
sixty-second window. Exhaustion reports Unavailable. Explicit subscriber-library retry resets accounting,
not ownership. Normal exits remove their attempt. The backend marks its attempt running after ownership
and records clean shutdown before relinquishing ownership; the launching host also observes exit.
The backend record keeps normal accounting correct when its launcher is gone.

Persisted launch-window timestamps use UTC across processes. A clock rollback fails closed until the
recorded window passes or explicit retry resets it. Subscriber and shutdown deadlines stay monotonic.
Accounting records do not grant ownership. Corrupt/non-private accounting fails instead of being replaced.

## Stop request

`IServiceConnector.StopAsync` stops a running service. It opens the installation and only connects: it never reserves
or launches. A connected peer is subscribed, `ServiceSubscription.RequestStopAsync` sends `StopMessage`, and the
subscription is disposed. No owner, or an owner already draining, gets no frame. `ServiceControlHost` answers a
`StopMessage` of its epoch with `BeginDrain`, so every connection closes with `ServiceDraining`, other programs' too,
and the service exits through its drain deadlines. A call in flight on a closed connection ends with it. `StopAsync`
then waits on `IServicePlatform.WaitUntilStoppedAsync` for the owner folder, bounded by the caller's token.

`WaitUntilStoppedAsync(pluginData)` polls the ownership lease, `owner.lock` in `<pluginData>/service/runtime`, every
100 ms and completes when no process holds it. It completes at once when the runtime folder or the lock file does not
exist, and it creates nothing.
The disposable service fixture composes the owner, listener, control host, package pin and shutdown
coordinator without opening databases. The fixture echoes complete validated request bodies through the common dispatcher.

The control host accepts the readiness timestamp after initialization and publication. The first-subscriber
window begins when clients can subscribe.
The process fixture includes an application-launcher mode that establishes its own subscription and exits
without managed disposal on a test signal. A second application's connection retains the backend and
its package lease. After its last release, the backend records normal exit without the original launcher.

## Request admission state

`ServiceOperationRegistry` tracks admitted connection identities and immutable operation allowlists under
monotonically increasing connection-local context revisions. Trusted backend/host registration supplies
these allowlists; request payloads cannot grant themselves authority. Domain adapters still enforce source,
file and account permissions. The registry snapshots request payloads and stamps the authenticated
connection identity. Duplicate active IDs fail. Independent connections have independent ID namespaces.

`ServiceRequestContext.RemainingTime` subtracts elapsed admission-clock time from the request deadline
and clamps the result to zero. Body transfer consumes the same budget as the handler. The property
creates no timer and changes neither cancellation nor publication authority.

Admission fails Busy at 32 active requests per connection or 256 per family. Cancel, deadline, context
revocation and connection closure signal cooperative stop without releasing a work slot. The dispatcher
must dispose its lease only when work settles. Cancel does not prove rollback. A stop reason records the
first signal; later revocation still invalidates publication authority independently. A subscriber never meets the
per-connection limit: `ServiceSubscription.InvokeAsync` holds one of the connection's 32 slots from before it sends a
request until its result arrives, and a call that gets no slot within its deadline returns Failed with Busy without
sending anything.

The caller declares each call's `ServiceRequestClass`, which reserves slots for the classes that hold fewer. A
`QuickWrite` or `LongSave` holds one of `ServiceProtocol.MaximumConnectionWrites` as well as one of the 32, so the rest
are only ever given to `Read` calls; a `LongSave` holds one of `ServiceProtocol.MaximumConnectionLongSaves` as well, so
a quick write always has the rest. The reservations sum to the 32, so the client never offers the service more than its
per-connection limit and the class does not travel: it is not on the wire, the service does not read it, and the
protocol version does not change with it. A service that keeps no store, such as host tools or Chromium, admits every
operation as a `Read`. The reservation exists because writes queued on a service's own write lock took every slot of
the connection and a read costing a few milliseconds then waited its whole deadline for one
([DSA-1291](https://darkspyre.atlassian.net/browse/DSA-1291)).

`ServiceControlHost.Operations` shares the lifecycle serialization lock. Subscription admits a connection;
EOF, Unsubscribe and drain remove its authority immediately. Admission checks also advance the lifecycle
deadlines, so a delayed timer cannot admit work after drain. Deadline/stop notifications use asynchronous task
continuations and never execute a handler while the serialization lock is held.

`CanPublish` is an instantaneous authority check, not a transferable permission. Final result publication
must be serialized with revocation by the dispatcher and fenced again at the client host. The common dispatcher uses the configured operation allowlist at context revision 1. It adds no original-file
permission and exposes no Harness callback or generation binding.

## Build boundary

Darkspyre.Common supplies the standalone MSBuild configuration. Its `build/LocalServices/ServicePlatform.props`
selects the target platform; each project retains its assembly name.
These projects compile without Harness imports, plugin packaging or Host dependency resolution.
The contracts and lifecycle framework use .NET references only. Debug symbols use portable PDBs;
repository metadata identifies Darkspyre.Common.

## Portable installation and ownership

`IServicePlatform` supplies installation, subscriber-native operations and backend ownership. The shared
`ServiceConnector` owns the connect/reserve/pin/launch loop and exit accounting. Its subscription owns no
process termination handle. Each build-selected platform composition exposes its own `ServicePlatform`.

The subscriber library calls `InstallAsync` with a trusted bundled manifest, its expected digest and the owner's
`ServiceFolders`, which it reads from its settings each time it installs. The shared installer holds the existing cache
catalog lock while installing, creating or reading `registration.json`, and selecting the verified package. Concurrent
installers retain one StoreId. An interrupted preferred selection reuses that registration. A different LayoutId fails
explicitly. Installation opens no database and starts no process. Host supplies no factory or registration. No platform
chooses a folder: every path derives from the owner's Plugin data folder `<P>` (`ServiceFolders.PluginData`).

| Path | Holds |
| --- | --- |
| `<P>/store/` | The service's store, created private by the service when it first owns it |
| `<P>/service/` | `registration.json`, created private by the library at the owner's install |
| `<P>/service/packages/` | The verified package cache |
| `<P>/service/runtime/` | Ownership lock, launch budget, discovery and the connection point |
| `<P>/service/scratch/` | The detached service's temporary folder |

One exception (DSA-1291): on Linux, Chromium's own temporary folder is not `<P>/service/scratch`. Its third-party
singleton socket has an 108-byte `AF_UNIX` `sun_path` limit that a long Plugin data folder can exceed, so
`ServiceInstaller.ScratchDirectory` gives it `$XDG_RUNTIME_DIR/darkspyre-chromium-<first 16 characters of P's sha256>`
instead, created mode 0700 like every other service folder. A session that does not set `XDG_RUNTIME_DIR` fails
installation with `ServiceErrorCode.Unavailable` rather than falling back to `/tmp`. Chromium on macOS and Windows, and
every other service family on every platform, is unaffected and keeps `<P>/service/scratch`. The folder is named from
`P`'s hash so two app instances with different Plugin data folders never share one; nothing currently removes it when
the service stops, the same as `<P>/service/scratch` itself. The hash is truncated because Chromium binds the socket
inside its own unique directory under this folder, so it binds the folder plus
`/org.chromium.Chromium.XXXXXX/SingletonSocket`, 45 characters, and that whole path has to fit the limit: with
`/run/user/<uid>` and `darkspyre-chromium-` only 28 characters of hash are left. The full 64 made the bound path 143
bytes and CEF aborted with `FATAL chrome/browser/process_singleton_posix.cc:315 Socket path too long` before any page
rendered (maelstrom 0.11.4978). Chromium's Linux AppArmor grant (`CheckSandbox`) needs no change for
this: its one rule, `userns,`, is scoped under `flags=(unconfined)`, which mediates only the user-namespace capability
and names no file path.

A second exception (DSA-1307): the PostgreSQL service family's temporary folder, which holds the PostgreSQL socket, is
`<runtime root>/darkspyre-pg-<first 16 characters of P's sha256>` on every platform, created mode 0700 like every other
service folder. The runtime root is `$XDG_RUNTIME_DIR` on Linux, with the same `Unavailable` failure and no `/tmp`
fallback as Chromium; on macOS the directory `confstr(_CS_DARWIN_USER_TEMP_DIR)` returns, with its `/var` alias
rewritten to `/private/var` because the installer opens it without following links; on Windows
`SHGetKnownFolderPath(FOLDERID_LocalAppData)` with `Temp` appended. The macOS and Windows platform installers resolve
that root natively and pass it to `ServiceInstaller.InstallAsync` as `userTemporaryDirectory`; every other family
passes an empty string, which nothing reads, and Linux reads the variable inside the installer. The root is never the
installing process's `TMPDIR` or `TEMP`, because a nested subscriber such as Search's detached backend has its own
long service scratch folder there. The hash is truncated for the same reason as Chromium's: PostgreSQL binds
`<folder>/.s.PGSQL.5432` and Darwin's `AF_UNIX` address holds 104 bytes, so the standard macOS root
`/private/var/folders/<2>/<30>/T` plus this folder and the socket name is about 101 bytes. A native lookup that fails
is an installation failure reported as `Unavailable`, never a fallback. The Inline repository's sandbox checks verify
the actual socket path on each platform.

The library creates its own `service` folder because a Plugin data folder need not be private. `registration.json` is
`{"storeId":"…","layoutId":"…","modelPath":"…"|null}`. It holds no folder path except the Model files folder, so the
owner's folder can move. A missing registration gets a new StoreId. A `ServiceFolders.ModelFiles` that differs from the
recorded one republishes it; null keeps it. The launch arguments read the registration at each launch and append
`--model-path <folder>` when it records one, so a service that starts after a change gets the folder recorded last; a
running service keeps the folder it started with. `ServiceStart.ModelPath` carries the value to the backend.

The owner passes `CreateIfMissing` true and the installer creates `<P>/service` with mode 0700. A program that joins
what the owner set up passes false: when `<P>/service` or its `registration.json` is missing, `InstallAsync` throws
`ServiceProtocolException` with `NotInstalled` before it writes anything. Every `IServiceInstallation` operation first
reads the registration and throws `NotInstalled` when it is gone, so a connection, launch or launch-accounting call never
recreates a moved or removed folder.
`TryOwnAsync` adopts the inherited package pin and acquires family ownership before store ownership.
The returned owner prepares private store/staging directories. The backend initializes storage before
`PublishAsync`. After admitted work and peers close, `CompleteAsync` removes discovery, records a normal
exit and releases ownership. Failed-start disposal never records normal exit.

`ServiceFileSystem` and `ServiceDirectory` are internal native-file seams. Cache verification, copying,
selection, collection and launch-budget state each have one implementation in the neutral framework.
Native permission checks, permanent leases, atomic directory publication and inherited pin adoption
belong to the selected platform assembly.

## Service callbacks

`ServiceControlHost.CallbackAsync` asks one subscriber connection to run a named operation and returns its answer. The
backend names the connection and the active request the callback serves. A callback is one `CapabilityRequestMessage`
with a JSON payload and a deadline, answered by one `CapabilityResultMessage`; it carries no body transfer, so its
payload and answer must each fit in one frame. A subscriber answer over the frame bound is replaced by Failed with
InvalidFrame before it is sent.

The subscriber runs `IServiceSubscription.CallbackHandler` on its own task, so the receive loop keeps reading. Without a
handler the callback fails with InvalidState; a handler exception fails it with Unavailable and the exception's type and
message. A deadline or the caller's
cancellation makes the service send a `CancelMessage` whose request ID is the callback ID and return Cancelled at once.
The subscriber then cancels the handler's token. A result that crosses that Cancel on the wire is ignored. A connection
that is gone, or closes before it answers, fails the callback with Unavailable. Subscription disposal cancels running
handlers and joins them.

## Business bodies and invalidations

`ServiceSubscription.InvokeAsync` sends one request with a fresh request ID and body transfer ID. The
caller owns its input stream. Accepted acknowledges admission; the client then sends bounded chunks.
`ServiceControlHost` validates sequence, total length and final SHA-256 before entering its handler.
Request spools live under the owner's private staging directory and are deleted when dispatch settles.

The single receive loop demultiplexes control, body and request messages. Writers hold the connection's gate
for one frame, allowing cancellation traffic between chunks. Result chunks precede the
terminal result reference. The client rejects incomplete or mismatched transfers and never returns
partial bytes as success. Service invalidations use the same subscription's `EventReceived` event.

A call's wait for its connection's turn is summed over the call's own frames, its request, each of its body chunks and
its Cancel, and reported once as the call ends, through the subscription's `CallWaited` event, when the sum reaches
`ServiceProtocol.ReportedFrameWait`. One line per call, not per frame. Frames that belong to no call, Subscribe,
Unsubscribe and Stop, are not counted. The report is the caller's own measurement and reaches the caller without the
service answering anything, so a stalled window is attributable even while the connection it happened on is stalled. A
handler that throws is ignored: a report never changes a call's outcome.

Cancellation before handler entry returns Cancelled without waiting for the admitted transfer to settle: the
request's own stop, which its deadline, its Cancel and a revocation all raise, ends the wait for its body. Its
remaining chunks are then dropped rather than refused, because refusing a frame ends the whole connection. A body
that is still queued behind other frames of the one subscription can otherwise outlast its request's deadline, and
until the request ends it holds one of the connection's admission slots. A handler
that stops after entry without a proven result returns OutcomeUnknown; when it threw, the result's error carries the
exception's type and message. A proven domain result remains
valid after caller cancellation. Lost transport reports an unknown submitted outcome; read adapters
interpret that transport failure as unavailable. There is no automatic business replay. The registry
slot remains occupied until the handler, or the wait for the request's body, and the result body's transfer finish,
and it is released before the Result
frame is sent, so a subscriber that reads the result finds the slot free. Connection disposal joins
that work before native ownership can be released.

## Linux ownership and launch

The Linux driver uses private descriptor-relative files and permanent flock leases. Its Unix socket
checks SO_PEERCRED against the effective user before the shared capability handshake. Detached
launch uses glibc posix_spawn with a new session and retains only null standard streams and the
inherited package lease. The native ABI implementation supports Linux x64 and ARM64 with glibc.
File inspection translates each architecture's `stat` layout into the same device, inode, link-count,
mode and user fields. Directory and no-follow open flags also use the architecture's ABI values.

The listener binds, and the client connects, through `/proc/self/fd/<descriptor>/<epoch>.sock`, where the descriptor is
the process's open runtime directory. That name stays short however long the runtime path is, so Linux's 108-byte
socket-path limit does not apply to the folder. Cache, registration, launch accounting and subscriber policy use the
same neutral implementations as macOS.

## Windows ownership and launch

The Windows driver uses protected current-user/SYSTEM file DACLs, rejects reparse points and checks
opened file identity. A host that runs as LocalSystem is the SYSTEM account itself, so the rule for the current user
and the rule for SYSTEM name one SID and the DACL holds one entry. The check counts the entries of the descriptor it
builds for the current user, never a fixed two, and still refuses a DACL that carries an entry beyond them. Family, store, catalog and launch ownership use LockFileEx on permanent files.
Package pins use read handles that permit only shared reads. Collection requires write access;
an inherited child handle therefore retains the pin after launcher exit. Adoption checks the permanent
file identity and clears inheritance without closing and reopening the handle.

Every private path the driver opens reaches CreateFileW in its extended-length form: `\\?\` and the full path.
CreateFileW otherwise normalizes a plain path against MAX_PATH and refuses a longer one with ERROR_PATH_NOT_FOUND,
because the .NET application host's manifest does not declare `longPathAware`. An owner folder of any length therefore
works in a detached service process as it does in its subscriber's. The extended form performs no normalization itself,
so the driver makes the path full first; package-relative payload paths use forward slashes.

The pipe endpoint uses an explicit current-user DACL and denies network access. The server compares
the impersonated TokenUser SID after reading the authentication prelude; the client checks the server
process TokenUser before sending it. Shared capability and protocol checks then establish the peer.
The pipe name is `Darkspyre.` and the lower-case hex SHA-256 of the upper-cased runtime folder path, a line feed and
the current user SID. Two copies of the app, each with its own folder, get two pipes.

CreateProcess receives a verified cached executable, a clean environment, null standard streams and
an explicit handle list containing the package pin. It creates a detached process group and requires
breakaway when the launching process belongs to a job. Failed independent launch reports unavailable.
Only the internal exit observer retains the process handle; subscriber disposal cannot terminate it.

## Native qualification fixture

AgenticTools tests select the same native platform as the test backend at build time. They exercise
concurrent installation, first/last subscribers, a package update with a live owner, launcher exit
with another subscriber, and inherited pin retention before managed child adoption. Request dispatch
checks use real framed streams. Cross-composition builds use separate artifact directories so restore
assets from one platform do not enter another platform's backend payload. The test project queries
the backend target path and refreshes its copied payload from that output directory. The pin handoff
fixture publishes its readiness PID through a rename after the complete write.

The fixture is framework dependent. Detached execution requires the matching .NET runtime in an
installation the apphost can discover. Invoking the test runner through a user-local dotnet executable
does not register that runtime for a detached apphost.

The sibling Search test project also exercises typed storage calls and independent invalidation readers
through real LocalServices frames. Its test-only friend access creates paired authenticated stream fixtures.

The Search build packager reuses the internal package capture path through a friend assembly.
Its platform composition supplies the same executable-file inspection used during installation.

## Subscriber packaging

`build/LocalServices/SubscriberPackage.targets` bundles a service with its subscriber library. The subscriber project
sets `LocalServiceProject`, `LocalServiceEntryPoint`, `LocalServiceMetadataPrefix`, `LocalServiceLayoutId` and
`LocalServicePackageFolder`, then imports the targets. Before the subscriber compiles, the targets build the packaging
tool in the subscriber's configuration, so a Release build of a solution that does not contain the tool finds it in
`bin/Release`. The tool's `capture`
command inventories the built service output and writes `manifest.json` and `ServicePackageMetadata.cs`, which carries
the `<prefix>.LayoutId` and `<prefix>.ClientBuildDigest` assembly metadata. The client digest covers the manifest and
the hashes of the subscriber's compile inputs and references. The payload is copied to `<folder>/payload/` and the
manifest to `<folder>/manifest.json` beside the subscriber, for builds and no-build publishes.

The payload defaults to the built service assembly's directory. A subscriber can set `LocalServicePayloadRoot` to an
absolute folder or a folder relative to that directory when its service stages a different layout. Chromium uses
`payload/` for its macOS application bundle, whose entry point sits under `Contents/MacOS` and whose framework and
helpers sit under `Contents/Frameworks`. Capture still inventories the complete staged tree.

A repository whose projects reference a service's libraries or receive a subscriber's payload imports
`build/LocalServices/LocalServiceConsumer.targets` once, from its `Directory.Build.targets`. Agent-ds, AgentDSPlugins,
Inference and Search do, and Darkspyre.Common does for its own libraries' references. The file applies to every project
of the repository:

- A solution build unsets Configuration and Platform for a referenced project outside the solution, which would build
  the LocalServices libraries in Debug under a Release consumer. The file sets
  `ShouldUnsetParentConfigurationAndPlatform` to false, so those libraries build in the consumer's configuration.
- After each build, `RemoveEmptyLocalServiceDirectories` removes folders without files from `<folder>/payload/` in the
  project's output, because incremental clean deletes files of an earlier payload layout but not their folders. The
  folder is the project's `LocalServicePackageFolder`, or `service` in a project that only copies the payload.

The folder's last segment must be `service`: the packaging tool's `finalize` command, run by Mac signing, refreshes every
`service/manifest.json` from its signed `payload/`.

## Wire documentation

The Contracts library emits XML documentation for wire envelopes, fields, lifecycle states and safe errors.
The runtime library emits documentation for subscriber leases, request admission, package pins and shutdown.
The macOS implementation emits documentation for native directory identities, lease ownership and connection setup.
The SDK reference reads this output alongside its assembly. Protocol values and message shapes remain unchanged.

## macOS fixture signing

The test backend executable uses Apple Development certificate
`96BA98550C1A060322A9B7A217D81A07A2C39BED` and the fixed identifier
`com.darkspyrestudios.localservices.tests.backend`. Sign the copied AgenticTools test output before
running its native lifecycle cases. The fixtures capture their package manifests from those signed bytes.
The test runner uses the private signed `dotnet` host that `scripts/signed-test-host.sh` creates under the stored
Core `default-temp-location` setting (`<that location>/signed-test-host/dotnet`), with identifier
`com.darkspyrestudios.agent.tests.testhost` and team `L469XNMGLQ`.
