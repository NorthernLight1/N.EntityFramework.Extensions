using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity.Core.Mapping;
using System.Dynamic;
using System.Linq;
using System.Linq.Expressions;
using N.EntityFramework.Extensions.Common;

namespace N.EntityFramework.Extensions
{
    internal class EntityDataReader<T> : IDataReader
    {
        public TableMapping TableMapping { get; set; }
        public Dictionary<long, T> EntityMap { get; set; }
        private readonly Dictionary<int, string> columnNames;
        private readonly Dictionary<string, int> columnIndexes;
        private long currentId;
        private readonly bool useInternalId;
        private readonly int tableFieldCount;
        private readonly IEnumerable<T> entities;
        private readonly IEnumerator<T> enumerator;
        private Dictionary<int, Func<T, object>> selectors;
        private readonly List<string[]> propertyPaths;
        private EntityValueMode valueMode;
        private readonly Dictionary<int, ConditionPropertyMapping> conditions;

        public EntityDataReader(TableMapping tableMapping, IEnumerable<T> entities, IEnumerable<string> inputColumns, bool useInternalId)
        {
            this.columnNames = new Dictionary<int, string>();
            this.columnIndexes = new Dictionary<string, int>();
            this.currentId = 0;
            this.useInternalId = useInternalId;
            this.tableFieldCount = tableMapping.Columns.Count;
            this.entities = entities;
            this.enumerator = entities.GetEnumerator();
            this.selectors = new Dictionary<int, Func<T, object>>();
            this.propertyPaths = new List<string[]>();
            this.conditions = new Dictionary<int, ConditionPropertyMapping>();
            this.EntityMap = new Dictionary<long, T>();
            this.FieldCount = 0;
            this.TableMapping = tableMapping;

            int i = 0;
            for (int c = 0; c < tableMapping.Columns.Count; c++)
            {
                var column = tableMapping.Columns[c];
                if (inputColumns == null || inputColumns.Contains(column.Column.Name))
                {
                    columnIndexes[column.Column.Name] = i;
                    columnNames[i] = column.Column.Name;
                    propertyPaths.Add(tableMapping.GetPropertyPath(c));
                    i++;
                }
            }

            var type = typeof(T);
            if (type.IsValueType || type == typeof(string))
            {
                this.valueMode = EntityValueMode.Value;
            }
            else if (type == typeof(object))
            {
                this.valueMode = EntityValueMode.Object;
            }
            else if (type.IsArray)
            {
                this.valueMode = EntityValueMode.Array;
            }
            else
            {
                this.valueMode = EntityValueMode.MemberAccess;
                for (int s = 0; s < propertyPaths.Count; s++)
                {
                    selectors[s] = BuildMemberSelector(type, propertyPaths[s]);
                }
            }
            foreach (var condition in TableMapping.Conditions)
            {
                conditions[i] = condition;
                columnIndexes[condition.Column.Name] = i;
                i++;
            }
            if (useInternalId)
            {
                columnIndexes[Constants.InternalId_ColumnName] = i;
                i++;
            }

            this.FieldCount = i;
        }

        private static object GetPathValue(object instance, string[] path)
        {
            object current = instance;
            foreach (var name in path)
            {
                if (current == null)
                    return null;
                var property = current.GetType().GetProperty(name);
                if (property == null)
                    return current;
                current = property.GetValue(current, null);
            }
            return current;
        }

        private static Func<T, object> BuildMemberSelector(Type entityType, string[] path)
        {
            var parameter = Expression.Parameter(entityType, "entity");
            return Expression.Lambda<Func<T, object>>(BuildMemberPath(parameter, path, 0), parameter).Compile();
        }

        private static Expression BuildMemberPath(Expression instance, string[] path, int index)
        {
            var access = Expression.PropertyOrField(instance, path[index]);
            if (index == path.Length - 1)
                return Expression.Convert(access, typeof(object));

            Expression rest = BuildMemberPath(access, path, index + 1);
            if (access.Type.IsValueType && Nullable.GetUnderlyingType(access.Type) == null)
                return rest;

            return Expression.Condition(
                Expression.NotEqual(access, Expression.Constant(null, access.Type)),
                rest,
                Expression.Constant(null, typeof(object)));
        }

        public object this[int i] => throw new NotImplementedException();

        public object this[string name] => throw new NotImplementedException();

        public int Depth { get; set; }

        public bool IsClosed => throw new NotImplementedException();

        public int RecordsAffected => throw new NotImplementedException();

        public int FieldCount { get; set; }

        public void Close()
        {
            throw new NotImplementedException();
        }

        public void Dispose()
        {
            selectors = null;
            enumerator.Dispose();
        }

        public bool GetBoolean(int i)
        {
            throw new NotImplementedException();
        }

        public byte GetByte(int i)
        {
            throw new NotImplementedException();
        }

        public long GetBytes(int i, long fieldOffset, byte[] buffer, int bufferoffset, int length)
        {
            throw new NotImplementedException();
        }

        public char GetChar(int i)
        {
            throw new NotImplementedException();
        }

        public long GetChars(int i, long fieldoffset, char[] buffer, int bufferoffset, int length)
        {
            throw new NotImplementedException();
        }

        public IDataReader GetData(int i)
        {
            throw new NotImplementedException();
        }

        public string GetDataTypeName(int i)
        {
            throw new NotImplementedException();
        }

        public DateTime GetDateTime(int i)
        {
            throw new NotImplementedException();
        }

        public decimal GetDecimal(int i)
        {
            throw new NotImplementedException();
        }

        public double GetDouble(int i)
        {
            throw new NotImplementedException();
        }

        public Type GetFieldType(int i)
        {
            throw new NotImplementedException();
        }

        public float GetFloat(int i)
        {
            throw new NotImplementedException();
        }

        public Guid GetGuid(int i)
        {
            throw new NotImplementedException();
        }

        public short GetInt16(int i)
        {
            throw new NotImplementedException();
        }

        public int GetInt32(int i)
        {
            throw new NotImplementedException();
        }

        public long GetInt64(int i)
        {
            throw new NotImplementedException();
        }

        public string GetName(int i)
        {
            throw new NotImplementedException();
        }

        public int GetOrdinal(string name)
        {
            return columnIndexes[name];
        }

        public DataTable GetSchemaTable()
        {
            throw new NotImplementedException();
        }

        public string GetString(int i)
        {
            throw new NotImplementedException();
        }

        public object GetValue(int i)
        {
            if (useInternalId && i == this.FieldCount - 1)
            {
                return this.currentId;
            }
            else
            {
                if (this.valueMode == EntityValueMode.Value)
                {
                    return enumerator.Current;
                }
                else if (this.valueMode == EntityValueMode.Object)
                {
                    var obj = (dynamic)enumerator.Current;
                    if (obj is IDynamicMetaObjectProvider)
                    {
                        return ((IDictionary<string, object>)obj)[this.columnNames[i]];
                    }
                    else if (i < this.propertyPaths.Count)
                    {
                        return GetPathValue(obj, this.propertyPaths[i]);
                    }
                    else
                    {
                        return conditions[i].GetPrivateFieldValue("Value");
                    }
                }
                else if (this.valueMode == EntityValueMode.Array)
                {
                    var array = enumerator.Current as object[];
                    return array[i];
                }
                else
                {
                    return i < selectors.Count ? selectors[i](enumerator.Current) : conditions[i].GetPrivateFieldValue("Value");
                }
            }

        }

        public int GetValues(object[] values)
        {
            throw new NotImplementedException();
        }

        public bool IsDBNull(int i)
        {
            throw new NotImplementedException();
        }

        public bool NextResult()
        {
            throw new NotImplementedException();
        }

        public bool Read()
        {
            bool moveNext = enumerator.MoveNext();

            if (moveNext && this.useInternalId)
            {
                this.currentId++;
                this.EntityMap.Add(this.currentId, enumerator.Current);
            }
            return moveNext;
        }
    }

    public enum EntityValueMode
    {
        Value = 1,
        Object = 2,
        MemberAccess = 3,
        Array = 4
    }
}