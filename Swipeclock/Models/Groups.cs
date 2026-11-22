using Swipeclock.Models;

public class Groups : ApiResponseBaseList<Group>
{
}

public class Group : SwipeClockSiteRecordBase
{
    public string? Name { get; set; }
}