namespace SD.Common.Core.Requests
{
    public class RemoveRequest : RequestBase
    {
        public required string Param1 { get; set; }
        public string? Param2 { get; set; }
        public string? Param3 { get; set; }
    }
}