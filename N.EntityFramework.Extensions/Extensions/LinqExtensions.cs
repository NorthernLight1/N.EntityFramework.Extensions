using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace N.EntityFramework.Extensions
{
    static class LinqExtensions
    {
        private static readonly Regex SqlStringLiteralRegex = new Regex(@"('(?:''|[^'])*')", RegexOptions.Compiled);

        internal static string GetExpressionValueAsString(MemberBinding binding)
        {
            return GetExpressionValueAsString(binding.GetPrivateFieldValue("Expression") as Expression);
        }
        internal static string GetExpressionValueAsString(Expression expression)
        {
            if (expression.NodeType == ExpressionType.Constant)
            {
                return ConvertToSqlValue((expression as ConstantExpression).Value);
            }
            else if (expression.NodeType == ExpressionType.MemberAccess)
            {
                if (expression.GetPrivateFieldValue("Expression") is ParameterExpression parameterExpression)
                {
                    return Expression.Lambda(expression).Body.ToString();
                }
                else
                {
                    return ConvertToSqlValue(Expression.Lambda(expression).Compile().DynamicInvoke());
                }
            }
            else if (expression.NodeType == ExpressionType.Convert)
            {
                return ConvertToSqlValue(Expression.Lambda(expression).Compile().DynamicInvoke());
            }
            else if (expression.NodeType == ExpressionType.Call)
            {
                var methodCallExpression = expression as MethodCallExpression;
                List<string> argValues = new List<string>();
                foreach (var argument in methodCallExpression.Arguments)
                {
                    argValues.Add(GetExpressionValueAsString(argument));
                }
                string methodFormat;
                switch (methodCallExpression.Method.Name)
                {
                    case "ToString":
                        methodFormat = string.Format("CONVERT(VARCHAR,{0})", argValues[0]);
                        break;
                    default:
                        methodFormat = string.Format("{0}({1})", methodCallExpression.Method.Name, string.Join(",", argValues));
                        break;
                }
                return methodFormat;
            }
            else
            {
                var leftExpression = expression.GetPrivateFieldValue("Left") as Expression;
                var rightExpression = expression.GetPrivateFieldValue("Right") as Expression;
                string leftValue = GetExpressionValueAsString(leftExpression);
                string rightValue = GetExpressionValueAsString(rightExpression);
                string joinValue = string.Empty;
                switch (expression.NodeType)
                {
                    case ExpressionType.Add:
                        joinValue = "+";
                        break;
                    case ExpressionType.Subtract:
                        joinValue = "-";
                        break;
                    case ExpressionType.Multiply:
                        joinValue = "*";
                        break;
                    case ExpressionType.Divide:
                        joinValue = "/";
                        break;
                    case ExpressionType.Modulo:
                        joinValue = "%";
                        break;
                }
                return string.Format("({0} {1} {2})", leftValue, joinValue, rightValue);
            }
        }

        private static string ConvertToSqlValue(object value)
        {
            if (value == null)
                return "NULL";
            if (value is string str)
                return "'" + str.Replace("'", "''") + "'";
            if (value is Guid guid)
                return $"'{guid}'";
            if (value is bool b)
                return b ? "1" : "0";
            if (value is DateTime dt)
                return "CAST('" + dt.ToString("yyyy-MM-ddTHH:mm:ss.fffffff") + "' AS DATETIME2)"; // Convert to ISO-8601
            if (value is DateTimeOffset dto)
                return "CAST('" + dto.ToString("yyyy-MM-ddTHH:mm:ss.fffffffzzz") + "' AS DATETIMEOFFSET)"; // Convert to ISO-8601
            var valueType = value.GetType();
            if (valueType.IsEnum)
                return Convert.ToString((int)value);
            if (!valueType.IsClass)
                return Convert.ToString(value, CultureInfo.InvariantCulture);

            throw new NotImplementedException("Unhandled data type.");
        }
        public static List<string> GetObjectProperties<T>(this Expression<Func<T, object>> expression)
        {
            if (expression == null)
            {
                return new List<string>();
            }
            var body = expression.Body is UnaryExpression unaryExpression ? unaryExpression.Operand : expression.Body;
            if (body is MemberExpression)
            {
                return new List<string>() { GetMemberPath(body) };
            }
            else if (body is NewExpression newExpression)
            {
                return newExpression.Arguments.Select((arg, i) =>
                {
                    var argument = arg is UnaryExpression unaryArg ? unaryArg.Operand : arg;
                    string path = GetMemberPath(argument);
                    return string.IsNullOrEmpty(path) && newExpression.Members != null ? newExpression.Members[i].Name : path;
                }).ToList();
            }
            else
            {
                throw new InvalidOperationException("GetObjectProperties() encountered an unsupported expression type");
            }
        }
        private static string GetMemberPath(Expression expression)
        {
            var parts = new List<string>();
            while (expression is MemberExpression member)
            {
                parts.Insert(0, member.Member.Name);
                expression = member.Expression;
            }
            return string.Join(".", parts);
        }
        internal static string ToSqlPredicate<T>(this Expression<T> expression, params string[] parameters)
        {
            var stringBuilder = new StringBuilder((string)expression.Body.GetPrivateFieldValue("DebugView"));
            int i = 0;
            foreach (var expressionParam in expression.Parameters)
            {
                if (parameters.Length <= i) break;
                stringBuilder.Replace((string)expressionParam.GetPrivateFieldValue("DebugView"), parameters[i]);
                i++;
            }
            stringBuilder.Replace("&&", "AND");
            stringBuilder.Replace("||", "OR");
            stringBuilder.Replace("==", "=");
            stringBuilder.Replace("!=", "<>");
            return stringBuilder.ToString();
        }
        internal static string ToSqlUpdateSetExpression<T>(this Expression<T> expression, string tableName, TableMapping tableMapping = null)
        {
            List<string> setValues = new List<string>();
            var memberInitExpression = expression.Body as MemberInitExpression;
            string oldPrefix = expression.Parameters.First().Name + ".";
            string newPrefix = tableName + ".";
            foreach (var binding in memberInitExpression.Bindings)
            {
                string expValue = GetExpressionValueAsString(binding);
                expValue = ReplaceOutsideSqlStringLiterals(expValue, oldPrefix, newPrefix);
                string columnName = tableMapping != null ? tableMapping.GetStoreColumnName(binding.Member.Name) : binding.Member.Name;
                setValues.Add(string.Format("{0}.[{1}]={2}", tableName, columnName, expValue));
            }
            return string.Join(",", setValues);
        }

        private static string ReplaceOutsideSqlStringLiterals(string input, string oldValue, string newValue)
        {
            var parts = SqlStringLiteralRegex.Split(input);
            for (int i = 0; i < parts.Length; i += 2)
                parts[i] = parts[i].Replace(oldValue, newValue);
            return string.Join("", parts);
        }
    }
}