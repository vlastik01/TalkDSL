# Migration gap — NuGet:Newtonsoft.Json

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Newtonsoft.Json
- **Message:** External NuGet package 'Newtonsoft.Json' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Not needed in migrated code: `Http get:` / `post:headers:body:` complete with the response body as a String, which the model stores as-is (e.g. `#remoteSettings`). No reflection-based serializer is emitted (Native AOT safe).

## Host / emitter notes

- Typed DTO deserialization (`JsonConvert.DeserializeObject<T>`) has no TalkDSL equivalent yet; pick fields in `update:model:` when a JSON primitive lands.
- Subject must stay `NuGet:Newtonsoft.Json` so `MatchesResolved` demotes the migrate diagnostic.
