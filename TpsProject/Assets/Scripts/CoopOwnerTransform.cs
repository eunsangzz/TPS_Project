using Unity.Netcode.Components;

public class CoopOwnerTransform : NetworkTransform
{
    // Keep the serialized type/GUID; all movement and teleports now originate on the server.
    protected override bool OnIsServerAuthoritative() => true;
}
