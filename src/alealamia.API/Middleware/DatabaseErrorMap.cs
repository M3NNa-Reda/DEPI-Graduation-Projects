using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace alealamia.API.Middleware;

/// <summary>
/// Turns database constraint failures into the right HTTP answer instead of a bare 500.
/// Only errors the client can cause are mapped; everything else stays an unhandled 500.
/// </summary>
public static class DatabaseErrorMap
{
    // 2601 / 2627: unique index or primary key violation. 547: foreign key / check constraint.
    // 2628 / 8152: string or binary data would be truncated.
    public static (int Status, string Title, string Detail)? Classify(int sqlErrorNumber) => sqlErrorNumber switch
    {
        2601 or 2627 => (StatusCodes.Status409Conflict, "Conflict", "A record with the same unique value already exists."),
        547 => (StatusCodes.Status409Conflict, "Conflict", "The request conflicts with related data (a referenced record is missing or still in use)."),
        2628 or 8152 => (StatusCodes.Status400BadRequest, "Invalid request", "A value is longer than the allowed length."),
        _ => null
    };

    public static (int Status, string Title, string Detail)? Classify(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: SqlException sql })
            return null;

        return Classify(sql.Number);
    }
}
