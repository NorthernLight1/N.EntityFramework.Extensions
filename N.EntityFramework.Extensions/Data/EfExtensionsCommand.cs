using System.Data.Common;
using System.Data.Entity.Infrastructure.Interception;

namespace N.EntityFramework.Extensions
{
    class EfExtensionsCommand
    {
        public EfExtensionsCommandType CommandType { get; set; }
        public string OldValue { get; set; }
        public string NewValue { get; set; }
        public DbConnection Connection { get; internal set; }

        internal bool Execute(DbCommand command, DbCommandInterceptionContext<DbDataReader> interceptionContext)
        {
            if (CommandType == EfExtensionsCommandType.ChangeTableName)
            {
                // Only apply (and allow the caller to consume) this rewrite when the target table
                // actually appears in the command, so a pending rewrite isn't applied to an
                // unrelated query that happens to run first on the same connection.
                if (string.IsNullOrEmpty(OldValue) || !command.CommandText.Contains(OldValue))
                {
                    return false;
                }
                command.CommandText = command.CommandText.Replace(OldValue, NewValue);
            }

            return true;
        }
    }
}