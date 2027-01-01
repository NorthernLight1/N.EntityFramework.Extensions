using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.Entity.Core.Metadata.Edm;
using System.Linq;
using System.Threading.Tasks;
using N.EntityFramework.Extensions.Common;

namespace N.EntityFramework.Extensions
{
    internal static class SqlUtil
    {
        internal static int ExecuteSql(string query, DbConnection connection, DbTransaction transaction, int? commandTimeout = null)
        {
            return SqlUtil.ExecuteSql(query, connection, transaction, null, commandTimeout);
        }
        internal static int ExecuteSql(string query, DbConnection connection, DbTransaction transaction, object[] parameters = null, int? commandTimeout = null)
        {
            using (var dbCommand = connection.CreateCommand())
            {
                dbCommand.CommandText = query;
                if (transaction != null)
                    dbCommand.Transaction = transaction;
                if (connection.State == ConnectionState.Closed)
                    connection.Open();
                if (commandTimeout.HasValue)
                    dbCommand.CommandTimeout = commandTimeout.Value;
                if (parameters != null)
                    dbCommand.Parameters.AddRange(parameters);
                return dbCommand.ExecuteNonQuery();
            }
        }
        internal static async System.Threading.Tasks.Task<int> ExecuteSqlAsync(string query, DbConnection connection, DbTransaction transaction, object[] parameters = null, int? commandTimeout = null)
        {
            using (var dbCommand = connection.CreateCommand())
            {
                dbCommand.CommandText = query;
                if (transaction != null)
                    dbCommand.Transaction = transaction;
                if (connection.State == ConnectionState.Closed)
                    await connection.OpenAsync();
                if (commandTimeout.HasValue)
                    dbCommand.CommandTimeout = commandTimeout.Value;
                if (parameters != null)
                    dbCommand.Parameters.AddRange(parameters);
                return await dbCommand.ExecuteNonQueryAsync();
            }
        }
        internal static object ExecuteScalar(string query, DbConnection connection, DbTransaction transaction, object[] parameters = null, int? commandTimeout = null)
        {
            
            using (var dbCommand = connection.CreateCommand())
            {
                dbCommand.CommandText = query;
                if (transaction != null)
                    dbCommand.Transaction = transaction;
                if (connection.State == ConnectionState.Closed)
                    connection.Open();
                if (commandTimeout.HasValue)
                    dbCommand.CommandTimeout = commandTimeout.Value;
                if (parameters != null)
                    dbCommand.Parameters.AddRange(parameters);

                return dbCommand.ExecuteScalar();
            }
            
        }
        internal static async Task<object> ExecuteScalarAsync(string query, DbConnection connection, DbTransaction transaction, object[] parameters = null, int? commandTimeout = null)
        {
            using (var dbCommand = connection.CreateCommand())
            {
                dbCommand.CommandText = query;
                if (transaction != null)
                    dbCommand.Transaction = transaction;
                if (connection.State == ConnectionState.Closed)
                    await connection.OpenAsync();
                if (commandTimeout.HasValue)
                    dbCommand.CommandTimeout = commandTimeout.Value;
                if (parameters != null)
                    dbCommand.Parameters.AddRange(parameters);

                return await dbCommand.ExecuteScalarAsync();
            }
        }
        internal static int ClearTable(string tableName, DbConnection connection, DbTransaction transaction)
        {
            return ExecuteSql(string.Format("DELETE FROM {0}", tableName), connection, transaction, null);
        }
        internal static string ConvertToColumnString(IEnumerable<string> columnNames)
        {
            return string.Join(",", columnNames);
        }
        internal static int ToggleIdentityInsert(bool enable, string tableName, DbConnection dbConnection, DbTransaction dbTransaction)
        {
            string boolString = enable ? "ON" : "OFF";
            return ExecuteSql(string.Format("SET IDENTITY_INSERT {0} {1}", tableName, boolString), dbConnection, dbTransaction, null);
        }

        internal static bool TableExists(string tableName, DbConnection dbConnection, DbTransaction dbTransaction)
        {
            return Convert.ToBoolean(ExecuteScalar(string.Format("SELECT CASE WHEN OBJECT_ID(N'{0}', N'U') IS NOT NULL THEN 1 ELSE 0 END", tableName),
                dbConnection, dbTransaction, null));
        }
        internal static bool HasIdentityColumn(string tableName, DbConnection dbConnection, DbTransaction dbTransaction)
        {
            return Convert.ToBoolean(ExecuteScalar(string.Format(
                "SELECT CASE WHEN OBJECT_ID(N'{0}', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'{0}')) THEN 1 ELSE 0 END",
                tableName), dbConnection, dbTransaction, null));
        }

        internal static object GetDBValue(object value)
        {
            return value == DBNull.Value ? null : value;
        }

        internal static int GetRowsAffected(int recordsAffected, int resultCount)
        {
            return recordsAffected >= 0 ? recordsAffected : resultCount;
        }

        internal static string GetStoreType(EdmProperty column)
        {
            if (column == null) throw new ArgumentNullException(nameof(column));

            string typeName = column.TypeName;
            if (string.IsNullOrEmpty(typeName))
                return "nvarchar(max)";

            switch (typeName.ToLowerInvariant())
            {
                case "timestamp":
                case "rowversion":
                    return "varbinary(8)";
                case "nvarchar":
                case "varchar":
                case "nchar":
                case "char":
                case "varbinary":
                case "binary":
                    if (column.IsMaxLength || !column.MaxLength.HasValue)
                        return typeName + "(max)";
                    return string.Format("{0}({1})", typeName, column.MaxLength.Value);
                case "decimal":
                case "numeric":
                    if (column.Precision.HasValue)
                        return string.Format("{0}({1},{2})", typeName, column.Precision.Value, column.Scale ?? 0);
                    return typeName;
                case "datetime2":
                case "time":
                case "datetimeoffset":
                    if (column.Precision.HasValue)
                        return string.Format("{0}({1})", typeName, column.Precision.Value);
                    return typeName;
                default:
                    return typeName;
            }
        }

        internal static List<SqlOutputColumn> BuildAutoMapOutputColumns(TableMapping tableMapping, IEnumerable<string> autoGeneratedColumnNames, bool includeDeletedValues)
        {
            var outputColumns = new List<SqlOutputColumn>
            {
                new SqlOutputColumn { Expression = "$action", Name = "c0", StoreType = "nvarchar(10)" },
                new SqlOutputColumn { Expression = string.Format("s.[{0}]", Constants.InternalId_ColumnName), Name = "c1", StoreType = "int" }
            };
            int i = 2;
            foreach (var autoGeneratedColumnName in autoGeneratedColumnNames)
            {
                var storeColumn = tableMapping.GetStoreColumn(autoGeneratedColumnName);
                string storeType = storeColumn != null ? GetStoreType(storeColumn) : "nvarchar(max)";
                outputColumns.Add(new SqlOutputColumn
                {
                    Expression = string.Format("inserted.[{0}]", autoGeneratedColumnName),
                    Name = "c" + i,
                    StoreType = storeType
                });
                i++;
                if (includeDeletedValues)
                {
                    outputColumns.Add(new SqlOutputColumn
                    {
                        Expression = string.Format("deleted.[{0}]", autoGeneratedColumnName),
                        Name = "c" + i,
                        StoreType = storeType
                    });
                    i++;
                }
            }
            return outputColumns;
        }

        /// <summary>
        /// Wraps a MERGE statement with OUTPUT INTO a table variable, then SELECT.
        /// SQL Server forbids OUTPUT (without INTO) on a target table that has triggers.
        /// </summary>
        internal static string WrapMergeWithOutputInto(string mergeSqlWithoutOutput, IList<SqlOutputColumn> outputColumns)
        {
            if (outputColumns == null || outputColumns.Count == 0)
                return mergeSqlWithoutOutput.TrimEnd() + ";";

            const string tableName = "@tmp_be_xx_output";
            string defs = string.Join(",", outputColumns.Select(o => string.Format("[{0}] {1}", o.Name, o.StoreType)));
            string expressions = string.Join(",", outputColumns.Select(o => o.Expression));
            string names = string.Join(",", outputColumns.Select(o => string.Format("[{0}]", o.Name)));
            return string.Format(
                "DECLARE {0} TABLE ({1});{2} OUTPUT {3} INTO {0} ({4}); SELECT {4} FROM {0};",
                tableName,
                defs,
                mergeSqlWithoutOutput.TrimEnd().TrimEnd(';'),
                expressions,
                names);
        }
    }

    internal class SqlOutputColumn
    {
        public string Expression { get; set; }
        public string Name { get; set; }
        public string StoreType { get; set; }
    }
}