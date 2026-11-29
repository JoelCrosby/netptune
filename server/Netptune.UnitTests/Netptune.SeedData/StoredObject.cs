using Netptune.Core.Storage;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed record StoredObject(StorageUploadOptions Options, byte[] Content);
