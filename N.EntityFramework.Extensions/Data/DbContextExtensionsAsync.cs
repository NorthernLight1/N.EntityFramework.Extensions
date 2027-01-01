using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using N.EntityFramework.Extensions.Common;
using N.EntityFramework.Extensions.Extensions;
using N.EntityFramework.Extensions.Sql;
using N.EntityFramework.Extensions.Util;

namespace N.EntityFramework.Extensions
{
    public static class DbContextExtensionsAsync
    {
        public async static Task<int> BulkDeleteAsync<T>(this DbContext context, IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class
        {
            return await context.BulkDeleteAsync(entities, new BulkDeleteOptions<T>(), cancellationToken);
        }
        public async static Task<int> BulkDeleteAsync<T>(this DbContext context, IEnumerable<T> entities, Action<BulkDeleteOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class
        {
            return await context.BulkDeleteAsync(entities, optionsAction.Build(), cancellationToken);
        }
        public async static Task<int> BulkDeleteAsync<T>(this DbContext context, IEnumerable<T> entities, BulkDeleteOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (entities == null) throw new ArgumentNullException(nameof(entities));
            if (options == null) throw new ArgumentNullException(nameof(options));

            var tableMapping = context.GetTableMapping<T>(options.ClrType);

            using (var dbTransactionContext = new DbTransactionContext(context, options))
            {
                var dbConnection = dbTransactionContext.Connection;
                var transaction = dbTransactionContext.CurrentTransaction;
                int rowsAffected;
                try
                {
                    string stagingTableName = CommonUtil.GetStagingTableName(tableMapping, options.UsePermanentTable, dbConnection);
                    string destinationTableName = string.Format("[{0}].[{1}]", tableMapping.Schema, tableMapping.TableName);
                    string[] keyColumnNames = options.DeleteOnCondition != null ? CommonUtil<T>.GetColumns(options.DeleteOnCondition, new[] { "s" })
                        : tableMapping.GetPrimaryKeyColumns().ToArray();

                    if (keyColumnNames.Length == 0 && options.DeleteOnCondition == null)
                        throw new InvalidDataException("BulkDelete requires that the entity have a primary key or the Options.DeleteOnCondition must be set.");

                    context.Database.CloneTable(destinationTableName, stagingTableName, keyColumnNames);
                    await BulkInsertAsync(entities, options, tableMapping, dbConnection, transaction, stagingTableName, keyColumnNames, SqlClientUtil.GetSqlBulkCopyOptionsKeepIdentity(dbConnection),
                        false, false, cancellationToken);
                    string deleteSql = string.Format("DELETE t FROM {0} s JOIN {1} t ON {2}", stagingTableName, destinationTableName,
                        CommonUtil<T>.GetJoinConditionSql(options.DeleteOnCondition, keyColumnNames));
                    rowsAffected = await SqlUtil.ExecuteSqlAsync(deleteSql, dbConnection, transaction, null, options.CommandTimeout);
                    context.Database.DropTable(stagingTableName);
                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
                return rowsAffected;
            }
        }
        public static async Task<List<T>> BulkFetchAsync<T, U>(this DbSet<T> dbSet, IEnumerable<U> entities, CancellationToken cancellationToken = default) where T : class, new()
        {
            return await dbSet.BulkFetchAsync(entities, new BulkFetchOptions<T>(), cancellationToken);
        }
        public static async Task<List<T>> BulkFetchAsync<T, U>(this DbSet<T> dbSet, IEnumerable<U> entities, Action<BulkFetchOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class, new()
        {
            return await dbSet.BulkFetchAsync(entities, optionsAction.Build(), cancellationToken);
        }
        public static async Task<List<T>> BulkFetchAsync<T, U>(this DbSet<T> dbSet, IEnumerable<U> entities, BulkFetchOptions<T> options, CancellationToken cancellationToken = default) where T : class, new()
        {
            var context = dbSet.GetDbContext();
            var tableMapping = context.GetTableMapping<T>();

            using (var dbTransactionContext = new DbTransactionContext(context, Enums.ConnectionBehavior.New, TransactionalBehavior.DoNotEnsureTransaction))
            {
                string selectSql, stagingTableName = string.Empty;
                var dbConnection = dbTransactionContext.Connection;
                var transaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    stagingTableName = CommonUtil.GetStagingTableName(tableMapping, true, dbConnection);
                    string destinationTableName = string.Format("[{0}].[{1}]", tableMapping.Schema, tableMapping.TableName);
                    string[] keyColumnNames = options.JoinOnCondition != null ? CommonUtil<T>.GetColumns(options.JoinOnCondition, new[] { "s" })
                        : tableMapping.GetPrimaryKeyColumns().ToArray();
                    IEnumerable<string> columnNames = CommonUtil.FilterColumns<T>(tableMapping.GetColumns(true, true), keyColumnNames, options.InputColumns, options.IgnoreColumns, tableMapping);
                    IEnumerable<string> columnsToFetch = CommonUtil.FormatColumns("t", columnNames);

                    if (keyColumnNames.Length == 0 && options.JoinOnCondition == null)
                        throw new InvalidDataException("BulkFetch requires that the entity have a primary key or the Options.JoinOnCondition must be set.");

                    await context.Database.CloneTableAsync(destinationTableName, stagingTableName, keyColumnNames, null, cancellationToken);
                    await BulkInsertAsync(entities, options, tableMapping, dbConnection, transaction, stagingTableName, keyColumnNames, SqlClientUtil.GetSqlBulkCopyOptionsKeepIdentity(dbConnection) , false, false, cancellationToken);
                    selectSql = string.Format("SELECT {0} FROM {1} s JOIN {2} t ON {3}", SqlUtil.ConvertToColumnString(columnsToFetch), stagingTableName, destinationTableName,
                        CommonUtil<T>.GetJoinConditionSql(options.JoinOnCondition, keyColumnNames));


                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
                var results = await context.FetchInternalAsync<T>(selectSql, cancellationToken);
                context.Database.DropTable(stagingTableName);
                return results;
            }
        }
        public async static Task FetchAsync<T>(this IQueryable<T> querable, Func<FetchResult<T>, Task> action, Action<FetchOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class, new()
        {
            await FetchAsync(querable, action, optionsAction.Build(), cancellationToken);
        }
        public async static Task FetchAsync<T>(this IQueryable<T> querable, Func<FetchResult<T>, Task> action, FetchOptions<T> options, CancellationToken cancellationToken = default) where T : class, new()
        {
            var dbContext = querable.GetDbContext();
            var tableMapping = dbContext.GetTableMapping<T>();

            var sqlQuery = SqlBuilder.Parse(querable.GetSql(), querable.GetObjectQuery());
            if (options.InputColumns != null || options.IgnoreColumns != null)
            {
                IEnumerable<string> columnNames = options.InputColumns != null
                    ? tableMapping.ToStoreColumnNames(options.InputColumns.GetObjectProperties())
                    : tableMapping.GetColumns(true);
                var ignoreColumnSet = options.IgnoreColumns != null
                    ? tableMapping.ToStoreColumnNames(options.IgnoreColumns.GetObjectProperties())
                    : Enumerable.Empty<string>();
                IEnumerable<string> columnsToFetch = CommonUtil.FormatColumns(columnNames.Where(o => !ignoreColumnSet.Contains(o)));
                sqlQuery.SelectColumns(columnsToFetch);
            }
            using (var command = dbContext.Database.CreateCommand(Enums.ConnectionBehavior.New))
            using (command.Connection) // ConnectionBehavior.New returns a cloned connection we own and must dispose
            {
                command.CommandText = sqlQuery.Sql;
                command.Parameters.AddRange(sqlQuery.Parameters);
                using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    //Read data
                    int batch = 1;
                    int count = 0;
                    int totalCount = 0;
                    var entities = new List<T>();
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        var entity = new T();
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            var value = reader.GetValue(i);
                            if (value == DBNull.Value)
                                value = null;
                            tableMapping.SetColumnValue(entity, reader.GetName(i), value);
                        }
                        entities.Add(entity);
                        count++;
                        totalCount++;
                        if (count == options.BatchSize)
                        {
                            await action(new FetchResult<T> { Results = entities, Batch = batch });
                            entities.Clear();
                            count = 0;
                            batch++;
                        }
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    if (entities.Count > 0)
                        await action(new FetchResult<T> { Results = entities, Batch = batch });
                }
            }
        }
        private static async Task<List<T>> FetchInternalAsync<T>(this DbContext dbContext, string sqlText, CancellationToken cancellationToken = default, object[] parameters = null) where T : class, new()
        {
            var tableMapping = dbContext.GetTableMapping<T>();
            using (var command = dbContext.Database.CreateCommand(Enums.ConnectionBehavior.New))
            using (command.Connection) // ConnectionBehavior.New returns a cloned connection we own and must dispose
            {
                command.CommandText = sqlText;
                if (parameters != null)
                    command.Parameters.AddRange(parameters);

                using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    var entities = new List<T>();
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        var entity = new T();
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            var value = reader.GetValue(i);
                            if (value == DBNull.Value)
                                value = null;
                            tableMapping.SetColumnValue(entity, reader.GetName(i), value);
                        }
                        entities.Add(entity);
                    }
                    return entities;
                }
            }
        }
        public async static Task<int> BulkInsertAsync<T>(this DbContext context, IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class
        {
            return await context.BulkInsertAsync<T>(entities, new BulkInsertOptions<T> { }, cancellationToken);
        }
        public async static Task<int> BulkInsertAsync<T>(this DbContext context, IEnumerable<T> entities, Action<BulkInsertOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class
        {
            return await context.BulkInsertAsync<T>(entities, optionsAction.Build(), cancellationToken);
        }
        public async static Task<int> BulkInsertAsync<T>(this DbContext context, IEnumerable<T> entities, BulkInsertOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (entities == null) throw new ArgumentNullException(nameof(entities));
            if (options == null) throw new ArgumentNullException(nameof(options));

            int rowsAffected = 0;
            var tableMapping = context.GetTableMapping<T>(options.ClrType);

            using (var dbTransactionContext = new DbTransactionContext(context, options))
            {
                try
                {
                    var dbConnection = dbTransactionContext.Connection;
                    var transaction = dbTransactionContext.CurrentTransaction;
                    string stagingTableName = CommonUtil.GetStagingTableName(tableMapping, options.UsePermanentTable, dbConnection);
                    string destinationTableName = string.Format("[{0}].[{1}]", tableMapping.Schema, tableMapping.TableName);

                    string[] primaryKeyColumnNames = tableMapping.GetPrimaryKeyColumns().ToArray();
                    IEnumerable<string> columnNames = CommonUtil.FilterColumns(tableMapping.GetColumns(options.KeepIdentity), primaryKeyColumnNames, options.InputColumns, options.IgnoreColumns, tableMapping);
                    var autoGeneratedColumnNames = (options.AutoMapOutput ? tableMapping.GetAutoGeneratedColumns() : Enumerable.Empty<string>()).ToList();
                    IEnumerable<string> columnsToInsert = CommonUtil.FormatColumns(columnNames);
                    if (options.InsertIfNotExists)
                    {
                        columnNames = columnNames.Union(primaryKeyColumnNames);
                    }

                    context.Database.CloneTable(destinationTableName, stagingTableName, columnNames, Common.Constants.InternalId_ColumnName);
                    var bulkInsertResult = await BulkInsertAsync(entities, options, tableMapping, dbConnection, transaction, stagingTableName, columnNames, SqlClientUtil.GetSqlBulkCopyOptionsKeepIdentity(dbConnection), true, true, cancellationToken);

                    var outputColumns = SqlUtil.BuildAutoMapOutputColumns(tableMapping, autoGeneratedColumnNames, false);
                    bool useOutput = options.AutoMapOutput && autoGeneratedColumnNames.Any();
                    string insertSqlText = string.Format("MERGE {0} t USING {1} s ON {2} WHEN NOT MATCHED THEN INSERT ({3}) VALUES ({3})",
                        destinationTableName,
                        stagingTableName,
                        options.InsertIfNotExists ? CommonUtil<T>.GetJoinConditionSql(options.InsertOnCondition, primaryKeyColumnNames, "t", "s") : "1=2",
                        SqlUtil.ConvertToColumnString(columnsToInsert));
                    insertSqlText = useOutput
                        ? SqlUtil.WrapMergeWithOutputInto(insertSqlText, outputColumns)
                        : insertSqlText + ";";

                    bool identityInsertOn = false;
                    BulkQueryResult bulkQueryResult;
                    try
                    {
                        if (options.KeepIdentity && tableMapping.HasIdentity)
                        {
                            SqlUtil.ToggleIdentityInsert(true, destinationTableName, dbConnection, transaction);
                            identityInsertOn = true;
                        }
                        bulkQueryResult = await context.BulkQueryAsync(insertSqlText, dbConnection, transaction, options, cancellationToken);
                    }
                    finally
                    {
                        if (identityInsertOn)
                            SqlUtil.ToggleIdentityInsert(false, destinationTableName, dbConnection, transaction);
                    }
                    rowsAffected = SqlUtil.GetRowsAffected(bulkQueryResult.RowsAffected, bulkQueryResult.Results.Count());

                    if (options.AutoMapOutput)
                    {
                        foreach (var result in bulkQueryResult.Results)
                        {
                            int entityId = (int)result[1];
                            var entity = bulkInsertResult.EntityMap[entityId];
                            for (int i = 0; i < autoGeneratedColumnNames.Count; i++)
                            {
                                tableMapping.SetColumnValue(entity, autoGeneratedColumnNames[i], SqlUtil.GetDBValue(result[i + 2]));
                            }
                        }
                    }

                    context.Database.DropTable(stagingTableName);
                    //ClearEntityStateToUnchanged(context, entities);
                    dbTransactionContext.Commit();
                    return rowsAffected;
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
            }
        }
        private async static Task<BulkInsertResult<T>> BulkInsertAsync<T>(IEnumerable<T> entities, BulkOptions options, TableMapping tableMapping, DbConnection dbConnection, DbTransaction transaction, string tableName,
            IEnumerable<string> inputColumns = null, Enum bulkCopyOptions = null, bool useInteralId = false, bool includeConditionColumns = true, CancellationToken cancellationToken = default)
        {
            using (var dataReader = new EntityDataReader<T>(tableMapping, entities, inputColumns, useInteralId))
            {
                dynamic sqlBulkCopy = SqlClientUtil.CreateSqlBulkCopy(dbConnection, transaction, tableName, bulkCopyOptions, options.BatchSize, options.CommandTimeout);
                try
                {
                    if (options.CommandTimeout.HasValue)
                    {
                        sqlBulkCopy.BulkCopyTimeout = options.CommandTimeout.Value;
                    }
                    foreach (var column in dataReader.TableMapping.Columns)
                    {
                        if (inputColumns == null || (inputColumns != null && inputColumns.Contains(column.Column.Name)))
                            sqlBulkCopy.ColumnMappings.Add(column.Column.Name, column.Column.Name);
                    }
                    if (includeConditionColumns)
                    {
                        foreach (var condition in dataReader.TableMapping.Conditions)
                        {
                            sqlBulkCopy.ColumnMappings.Add(condition.Column.Name, condition.Column.Name);
                        }
                    }
                    if (useInteralId)
                    {
                        sqlBulkCopy.ColumnMappings.Add(Constants.InternalId_ColumnName, Constants.InternalId_ColumnName);
                    }
                    await sqlBulkCopy.WriteToServerAsync(dataReader, cancellationToken);

                    return new BulkInsertResult<T>
                    {
                        RowsAffected = Convert.ToInt32(GetPrivateFieldValue(sqlBulkCopy, "_rowsCopied")),
                        EntityMap = dataReader.EntityMap
                    };
                }
                finally
                {
                    (sqlBulkCopy as IDisposable)?.Dispose();
                }
            }
        }
        private static object GetPrivateFieldValue(object obj, string fieldName)
        {
            var fieldInfo = obj.GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return fieldInfo?.GetValue(obj);
        }
        public async static Task<BulkMergeResult<T>> BulkMergeAsync<T>(this DbContext context, IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class
        {
            return await BulkMergeAsync(context, entities, new BulkMergeOptions<T>(), cancellationToken);
        }
        public async static Task<BulkMergeResult<T>> BulkMergeAsync<T>(this DbContext context, IEnumerable<T> entities, BulkMergeOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            return await InternalBulkMergeAsync(context, entities, options, cancellationToken);
        }
        public async static Task<BulkMergeResult<T>> BulkMergeAsync<T>(this DbContext context, IEnumerable<T> entities, Action<BulkMergeOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class
        {
            return await BulkMergeAsync(context, entities, optionsAction.Build(), cancellationToken);
        }
        public async static Task<int> BulkSaveChangesAsync(this DbContext dbContext)
        {
            return await dbContext.BulkSaveChangesAsync(true, true);
        }
        public async static Task<int> BulkSaveChangesAsync(this DbContext dbContext, bool acceptAllChangesOnSuccess = true, CancellationToken cancellationToken = default)
        {
            return await dbContext.BulkSaveChangesAsync(acceptAllChangesOnSuccess, true, cancellationToken);
        }
        public async static Task<int> BulkSaveChangesAsync(this DbContext dbContext, bool acceptAllChangesOnSuccess = true, bool autoMapOutput = true, CancellationToken cancellationToken = default)
        {
            int rowsAffected = 0;
            var entries = dbContext.GetEntriesToSave();
            bool ownsTransaction = dbContext.Database.CurrentTransaction == null;
            var transaction = ownsTransaction ? dbContext.Database.BeginTransaction() : dbContext.Database.CurrentTransaction;
            try
            {
                foreach (var saveEntryGroup in entries.GroupBy(o => new { EntityType = o.Entity.GetType(), o.State }))
                {
                    var key = saveEntryGroup.Key;
                    var entities = saveEntryGroup.AsEnumerable().Select(o => o.Entity);
                    if (key.State == EntityState.Added)
                    {
                        rowsAffected += await dbContext.BulkInsertAsync(entities, o => { o.ClrType = key.EntityType; o.AutoMapOutput = autoMapOutput; }, cancellationToken);
                    }
                    else if (key.State == EntityState.Modified)
                    {
                        rowsAffected += await dbContext.BulkUpdateAsync(entities, o => { o.ClrType = key.EntityType; }, cancellationToken);
                    }
                    else if (key.State == EntityState.Deleted)
                    {
                        rowsAffected += await dbContext.BulkDeleteAsync(entities, o => { o.ClrType = key.EntityType; }, cancellationToken);
                    }
                }

                if (acceptAllChangesOnSuccess)
                {
                    foreach (var entry in entries)
                    {
                        entry.State = EntityState.Unchanged;
                    }
                }

                if (ownsTransaction)
                    transaction.Commit();
                return rowsAffected;
            }
            catch
            {
                if (ownsTransaction)
                    transaction.Rollback();
                throw;
            }
            finally
            {
                if (ownsTransaction)
                    transaction.Dispose();
            }
        }
        public async static Task<BulkSyncResult<T>> BulkSyncAsync<T>(this DbContext context, IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class
        {
            return await BulkSyncAsync(context, entities, new BulkSyncOptions<T>(), cancellationToken);
        }
        public async static Task<BulkSyncResult<T>> BulkSyncAsync<T>(this DbContext context, IEnumerable<T> entities, Action<BulkSyncOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class
        {
            return BulkSyncResult<T>.Map(await InternalBulkMergeAsync(context, entities, optionsAction.Build(), cancellationToken));
        }
        public async static Task<BulkSyncResult<T>> BulkSyncAsync<T>(this DbContext context, IEnumerable<T> entities, BulkSyncOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            return BulkSyncResult<T>.Map(await InternalBulkMergeAsync(context, entities, options, cancellationToken));
        }
        private async static Task<BulkMergeResult<T>> InternalBulkMergeAsync<T>(this DbContext context, IEnumerable<T> entities, BulkMergeOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            int rowsAffected = 0;
            var outputRows = new List<BulkMergeOutputRow<T>>();
            var tableMapping = context.GetTableMapping<T>();
            int rowsInserted = 0;
            int rowsUpdated = 0;
            int rowsDeleted = 0;
            string stagingTableName = String.Empty;

            using (var dbTransactionContext = new DbTransactionContext(context, options))
            {
                var dbConnection = dbTransactionContext.Connection;
                var transaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    stagingTableName = CommonUtil.GetStagingTableName(tableMapping, options.UsePermanentTable, dbConnection);
                    string destinationTableName = string.Format("[{0}].[{1}]", tableMapping.Schema, tableMapping.TableName);
                    string[] columnNames = tableMapping.GetColumns().ToArray();
                    string[] primaryKeyColumnNames = tableMapping.GetPrimaryKeyColumns().ToArray();
                    IEnumerable<string> autoGeneratedColumnNames = options.AutoMapOutput ? tableMapping.GetAutoGeneratedColumns() : new string[] { };

                    if (primaryKeyColumnNames.Length == 0 && options.MergeOnCondition == null)
                        throw new InvalidDataException("BulkMerge requires that the entity have a primary key or the Options.MergeOnCondition must be set.");

                    context.Database.CloneTable(destinationTableName, stagingTableName, null, Common.Constants.InternalId_ColumnName);
                    var bulkInsertResult = await BulkInsertAsync(entities, options, tableMapping, dbConnection, transaction, stagingTableName, null, SqlClientUtil.GetSqlBulkCopyOptionsKeepIdentity(dbConnection), true, true, cancellationToken);

                    var ignoreOnInsert = tableMapping.ToStoreColumnNames(options.GetIgnoreColumnsOnInsert()).ToList();
                    var ignoreOnUpdate = tableMapping.ToStoreColumnNames(options.GetIgnoreColumnsOnUpdate()).ToList();
                    IEnumerable<string> columnsToInsert = CommonUtil.FormatColumns(columnNames.Where(o => !ignoreOnInsert.Contains(o)));
                    IEnumerable<string> columnstoUpdate = CommonUtil.FormatColumns(columnNames.Where(o => !ignoreOnUpdate.Contains(o))).Select(o => string.Format("t.{0}=s.{0}", o));
                    var autoGeneratedColumnNameList = autoGeneratedColumnNames.ToList();
                    var outputColumns = SqlUtil.BuildAutoMapOutputColumns(tableMapping, autoGeneratedColumnNameList, true);

                    string mergeSqlText = string.Format("MERGE {0} t USING {1} s ON ({2}) WHEN NOT MATCHED BY TARGET THEN INSERT ({3}) VALUES ({3}) WHEN MATCHED THEN UPDATE SET {4}{5}",
                        destinationTableName, stagingTableName, CommonUtil<T>.GetJoinConditionSql(options.MergeOnCondition, primaryKeyColumnNames, "s", "t"),
                        SqlUtil.ConvertToColumnString(columnsToInsert),
                        SqlUtil.ConvertToColumnString(columnstoUpdate),
                        options.DeleteIfNotMatched ? " WHEN NOT MATCHED BY SOURCE THEN DELETE " : "");
                    mergeSqlText = options.AutoMapOutput
                        ? SqlUtil.WrapMergeWithOutputInto(mergeSqlText, outputColumns)
                        : mergeSqlText + ";";

                    var bulkQueryResult = await context.BulkQueryAsync(mergeSqlText, dbConnection, transaction, options, cancellationToken);
                    rowsAffected = SqlUtil.GetRowsAffected(bulkQueryResult.RowsAffected, bulkQueryResult.Results.Count());

                    if (options.AutoMapOutput)
                    {
                        foreach (var result in bulkQueryResult.Results)
                        {
                            object entity = null;
                            string action = (string)result[0];
                            if (action != SqlMergeAction.Delete)
                            {
                                int entityId = (int)result[1];
                                entity = bulkInsertResult.EntityMap[entityId];
                                if (entity != null)
                                {
                                    // Each auto-generated column contributes two output columns (inserted + deleted),
                                    // so step by 2 and read the "inserted" value at index 2 + (k * 2).
                                    for (int k = 0; k < autoGeneratedColumnNameList.Count; k++)
                                    {
                                        tableMapping.SetColumnValue(entity, autoGeneratedColumnNameList[k], SqlUtil.GetDBValue(result[2 + (k * 2)]));
                                    }
                                }
                            }
                            outputRows.Add(new BulkMergeOutputRow<T>(action));

                            if (action == SqlMergeAction.Insert) rowsInserted++;
                            else if (action == SqlMergeAction.Update) rowsUpdated++;
                            else if (action == SqlMergeAction.Delete) rowsDeleted++;
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                    }
                    context.Database.DropTable(stagingTableName);

                    //ClearEntityStateToUnchanged(context, entities);
                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }

                return new BulkMergeResult<T>
                {
                    Output = outputRows,
                    RowsAffected = rowsAffected,
                    RowsDeleted = rowsDeleted,
                    RowsInserted = rowsInserted,
                    RowsUpdated = rowsUpdated,
                };
            }
        }
        public async static Task<int> BulkUpdateAsync<T>(this DbContext context, IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class
        {
            return await BulkUpdateAsync<T>(context, entities, new BulkUpdateOptions<T>(), cancellationToken);
        }
        public async static Task<int> BulkUpdateAsync<T>(this DbContext context, IEnumerable<T> entities, Action<BulkUpdateOptions<T>> optionsAction, CancellationToken cancellationToken = default) where T : class
        {
            return await BulkUpdateAsync<T>(context, entities, optionsAction.Build(), cancellationToken);
        }
        public async static Task<int> BulkUpdateAsync<T>(this DbContext context, IEnumerable<T> entities, BulkUpdateOptions<T> options, CancellationToken cancellationToken = default) where T : class
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (entities == null) throw new ArgumentNullException(nameof(entities));
            if (options == null) throw new ArgumentNullException(nameof(options));

            int rowsUpdated = 0;
            var outputRows = new List<BulkMergeOutputRow<T>>();
            var tableMapping = context.GetTableMapping<T>(options.ClrType);

            using (var dbTransactionContext = new DbTransactionContext(context, options))
            {
                var dbConnection = dbTransactionContext.Connection;
                var transaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    string stagingTableName = CommonUtil.GetStagingTableName(tableMapping, options.UsePermanentTable, dbConnection);
                    string destinationTableName = string.Format("[{0}].[{1}]", tableMapping.Schema, tableMapping.TableName);
                    string[] primaryKeyColumnNames = tableMapping.GetPrimaryKeyColumns().ToArray();
                    IEnumerable<string> columnNames = CommonUtil.FilterColumns(tableMapping.GetColumns(), primaryKeyColumnNames, options.InputColumns, options.IgnoreColumns, tableMapping);

                    if (primaryKeyColumnNames.Length == 0 && options.UpdateOnCondition == null)
                        throw new InvalidDataException("BulkUpdate requires that the entity have a primary key or the Options.UpdateOnCondition must be set.");

                    context.Database.CloneTable(destinationTableName, stagingTableName);
                    await BulkInsertAsync(entities, options, tableMapping, dbConnection, transaction, stagingTableName, null, SqlClientUtil.GetSqlBulkCopyOptionsKeepIdentity(dbConnection), false, true, cancellationToken);

                    var ignoreColumnSet = options.IgnoreColumns != null
                        ? tableMapping.ToStoreColumnNames(options.IgnoreColumns.GetObjectProperties())
                        : Enumerable.Empty<string>();
                    IEnumerable<string> columnstoUpdate = CommonUtil.FormatColumns(columnNames.Where(o => !ignoreColumnSet.Contains(o)));

                    string updateSetExpression = string.Join(",", columnstoUpdate.Select(o => string.Format("t.{0}=s.{0}", o)));
                    string updateSql = string.Format("UPDATE t SET {0} FROM {1} AS s JOIN {2} AS t ON {3}; SELECT @@RowCount;",
                        updateSetExpression, stagingTableName, destinationTableName, CommonUtil<T>.GetJoinConditionSql(options.UpdateOnCondition, primaryKeyColumnNames, "s", "t"));

                    rowsUpdated = await context.Database.ExecuteSqlCommandAsync(options.TransactionalBehavior, updateSql, cancellationToken);
                    context.Database.DropTable(stagingTableName);

                    //ClearEntityStateToUnchanged(context, entities);
                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }

                return rowsUpdated;
            }
        }
        private async static Task<BulkQueryResult> BulkQueryAsync(this DbContext context, string sqlText, DbConnection dbConnection, DbTransaction transaction, BulkOptions options, CancellationToken cancellationToken = default)
        {
            var results = new List<object[]>();
            var columns = new List<string>();
            using (var command = dbConnection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sqlText;
                if (options.CommandTimeout.HasValue)
                {
                    command.CommandTimeout = options.CommandTimeout.Value;
                }
                using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    //Get column names
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        columns.Add(reader.GetName(i));
                    }
                    //Read data
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        Object[] values = new Object[reader.FieldCount];
                        reader.GetValues(values);
                        results.Add(values);
                    }
                    return new BulkQueryResult
                    {
                        Columns = columns,
                        Results = results,
                        RowsAffected = reader.RecordsAffected
                    };
                }
            }
        }
        public async static Task<int> DeleteFromQueryAsync<T>(this IQueryable<T> querable, int? commandTimeout = null, CancellationToken cancellationToken = default) where T : class
        {
            int rowAffected = 0;
            var dbContext = querable.GetDbContext();
            using (var dbTransactionContext = new DbTransactionContext(dbContext, commandTimeout: commandTimeout))
            {
                var dbConnection = dbTransactionContext.Connection;
                var dbTransaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    var sqlQuery = SqlBuilder.Parse(querable.GetSql(), querable.GetObjectQuery());
                    //Ignore empty list
                    if (!sqlQuery.Clauses.Any(o => o.Name == "FROM" && o.InputText.EndsWith("[SingleRowTable1]")))
                    {
                        sqlQuery.ChangeToDelete();
                        rowAffected = await dbContext.Database.ExecuteSqlCommandAsync(sqlQuery.Sql, cancellationToken, sqlQuery.Parameters);
                    }
                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
            }
            return rowAffected;
        }
        public async static Task<int> InsertFromQueryAsync<T>(this IQueryable<T> querable, string tableName, Expression<Func<T, object>> insertObjectExpression, int? commandTimeout = null,
            CancellationToken cancellationToken = default) where T : class
        {
            int rowAffected = 0;
            var dbContext = querable.GetDbContext();
            using (var dbTransactionContext = new DbTransactionContext(dbContext, commandTimeout: commandTimeout))
            {
                var dbConnection = dbTransactionContext.Connection;
                var dbTransaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    var sqlQuery = SqlBuilder.Parse(querable.GetSql(), querable.GetObjectQuery());
                    tableName = CommonUtil.FormatTableName(tableName);
                    var tableMapping = dbContext.GetTableMapping<T>();
                    if (SqlUtil.TableExists(tableName, dbConnection, dbTransaction))
                    {
                        sqlQuery.ChangeToInsert(tableName, insertObjectExpression, tableMapping);
                        bool identityInsertOn = false;
                        try
                        {
                            if (SqlUtil.HasIdentityColumn(tableName, dbConnection, dbTransaction))
                            {
                                SqlUtil.ToggleIdentityInsert(true, tableName, dbConnection, dbTransaction);
                                identityInsertOn = true;
                            }
                            rowAffected = await dbContext.Database.ExecuteSqlCommandAsync(sqlQuery.Sql, cancellationToken, sqlQuery.Parameters.ToArray());
                        }
                        finally
                        {
                            if (identityInsertOn)
                                SqlUtil.ToggleIdentityInsert(false, tableName, dbConnection, dbTransaction);
                        }
                    }
                    else
                    {
                        sqlQuery.Clauses.First().InputText += string.Format(" INTO {0}", tableName);
                        rowAffected = await dbContext.Database.ExecuteSqlCommandAsync(sqlQuery.Sql, cancellationToken, sqlQuery.Parameters.ToArray());
                    }

                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
            }
            return rowAffected;
        }
        public async static Task<int> UpdateFromQueryAsync<T>(this IQueryable<T> querable, Expression<Func<T, T>> updateExpression, int? commandTimeout = null,
            CancellationToken cancellationToken = default) where T : class
        {
            int rowAffected = 0;
            var dbContext = querable.GetDbContext();
            using (var dbTransactionContext = new DbTransactionContext(dbContext, commandTimeout: commandTimeout))
            {
                var dbConnection = dbTransactionContext.Connection;
                var dbTransaction = dbTransactionContext.CurrentTransaction;
                try
                {
                    var sqlQuery = SqlBuilder.Parse(querable.GetSql(), querable.GetObjectQuery());
                    var tableMapping = dbContext.GetTableMapping<T>();
                    if (!sqlQuery.Clauses.Any(o => o.Name == "FROM" && o.InputText.EndsWith("[SingleRowTable1]")))
                    {
                        sqlQuery.ChangeToUpdate(sqlQuery.GetTableAlias(), updateExpression, tableMapping);
                        rowAffected = await dbContext.Database.ExecuteSqlCommandAsync(sqlQuery.Sql, cancellationToken, sqlQuery.Parameters.ToArray());
                    }
                    dbTransactionContext.Commit();
                }
                catch (Exception)
                {
                    dbTransactionContext.Rollback();
                    throw;
                }
            }
            return rowAffected;
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, String filePath, CancellationToken cancellationToken = default) where T : class
        {
            return await QueryToCsvFileAsync<T>(querable, filePath, new QueryToFileOptions(), cancellationToken);
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, Stream stream, CancellationToken cancellationToken = default) where T : class
        {
            return await QueryToCsvFileAsync<T>(querable, stream, new QueryToFileOptions(), cancellationToken);
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, String filePath, Action<QueryToFileOptions> optionsAction,
            CancellationToken cancellationToken = default) where T : class
        {
            return await QueryToCsvFileAsync<T>(querable, filePath, optionsAction.Build(), cancellationToken);
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, Stream stream, Action<QueryToFileOptions> optionsAction,
            CancellationToken cancellationToken = default) where T : class
        {
            return await QueryToCsvFileAsync<T>(querable, stream, optionsAction.Build(), cancellationToken);
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, String filePath, QueryToFileOptions options,
            CancellationToken cancellationToken = default) where T : class
        {
            using (var fileStream = File.Create(filePath))
            {
                return await QueryToCsvFileAsync<T>(querable, fileStream, options, cancellationToken);
            }
        }
        public async static Task<QueryToFileResult> QueryToCsvFileAsync<T>(this IQueryable<T> querable, Stream stream, QueryToFileOptions options,
            CancellationToken cancellationToken = default) where T : class
        {
            return await InternalQueryToFileAsync<T>(querable, stream, options, cancellationToken);
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, string filePath, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            return await SqlQueryToCsvFileAsync(database, filePath, new QueryToFileOptions(), sqlText, parameters, cancellationToken);
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, Stream stream, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            return await SqlQueryToCsvFileAsync(database, stream, new QueryToFileOptions(), sqlText, parameters, cancellationToken);
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, string filePath, Action<QueryToFileOptions> optionsAction, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            return await SqlQueryToCsvFileAsync(database, filePath, optionsAction.Build(), sqlText, parameters, cancellationToken);
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, Stream stream, Action<QueryToFileOptions> optionsAction, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            return await SqlQueryToCsvFileAsync(database, stream, optionsAction.Build(), sqlText, parameters, cancellationToken);
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, string filePath, QueryToFileOptions options, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            using (var fileStream = File.Create(filePath))
            {
                return await SqlQueryToCsvFileAsync(database, fileStream, options, sqlText, parameters, cancellationToken);
            }
        }
        public async static Task<QueryToFileResult> SqlQueryToCsvFileAsync(this Database database, Stream stream, QueryToFileOptions options, string sqlText, object[] parameters,
            CancellationToken cancellationToken = default)
        {
            var dbConnection = database.Connection;
            return await InternalQueryToFileAsync(dbConnection, stream, options, sqlText, parameters, cancellationToken);
        }
        public async static Task ClearAsync<T>(this DbSet<T> dbSet, CancellationToken cancellationToken = default) where T : class
        {
            var dbContext = dbSet.GetDbContext();
            var tableMapping = dbContext.GetTableMapping<T>();
            await dbContext.Database.ClearTableAsync(tableMapping.FullQualifiedTableName, cancellationToken);
        }
        public async static Task TruncateAsync<T>(this DbSet<T> dbSet, CancellationToken cancellationToken = default) where T : class
        {
            var dbContext = dbSet.GetDbContext();
            var tableMapping = dbContext.GetTableMapping<T>();
            await dbContext.Database.TruncateTableAsync(tableMapping.FullQualifiedTableName, false, cancellationToken);
        }
        private async static Task<QueryToFileResult> InternalQueryToFileAsync<T>(this IQueryable<T> querable, Stream stream, QueryToFileOptions options,
            CancellationToken cancellationToken = default) where T : class
        {
            var dbContext = querable.GetDbContext();
            var dbConnection = dbContext.Database.Connection;
            return await InternalQueryToFileAsync(dbConnection, stream, options, querable.GetSql(), null, cancellationToken);
        }
        private async static Task<QueryToFileResult> InternalQueryToFileAsync(DbConnection dbConnection, Stream stream, QueryToFileOptions options, string sqlText, object[] parameters = null,
            CancellationToken cancellationToken = default)
        {
            int dataRowCount = 0;
            int totalRowCount = 0;
            long bytesWritten = 0;

            //Open datbase connection
            if (dbConnection.State == ConnectionState.Closed)
                await dbConnection.OpenAsync();

            using (var command = dbConnection.CreateCommand())
            {

                command.CommandText = sqlText;

                if (parameters != null)
                {
                    command.Parameters.AddRange(parameters);
                }
                if (options.CommandTimeout.HasValue)
                {
                    command.CommandTimeout = options.CommandTimeout.Value;
                }

                using (var streamWriter = new StreamWriter(stream))
                using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    //Header row
                    if (options.IncludeHeaderRow)
                    {
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            streamWriter.Write(options.TextQualifer);
                            streamWriter.Write(CommonUtil.ToCsvField(reader.GetName(i), options.TextQualifer));
                            streamWriter.Write(options.TextQualifer);
                            if (i != reader.FieldCount - 1)
                            {
                                await streamWriter.WriteAsync(options.ColumnDelimiter);
                            }
                        }
                        totalRowCount++;
                        await streamWriter.WriteAsync(options.RowDelimiter);
                    }
                    //Write data rows to file
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        Object[] values = new Object[reader.FieldCount];
                        reader.GetValues(values);
                        for (int i = 0; i < values.Length; i++)
                        {
                            streamWriter.Write(options.TextQualifer);
                            streamWriter.Write(CommonUtil.ToCsvField(values[i], options.TextQualifer));
                            streamWriter.Write(options.TextQualifer);
                            if (i != values.Length - 1)
                            {
                                await streamWriter.WriteAsync(options.ColumnDelimiter);
                            }
                        }
                        await streamWriter.WriteAsync(options.RowDelimiter);
                        dataRowCount++;
                        totalRowCount++;
                    }
                    await streamWriter.FlushAsync();
                    bytesWritten = streamWriter.BaseStream.Length;
                }
                return new QueryToFileResult()
                {
                    BytesWritten = bytesWritten,
                    DataRowCount = dataRowCount,
                    TotalRowCount = totalRowCount
                };
            }
            
        }
    }
}