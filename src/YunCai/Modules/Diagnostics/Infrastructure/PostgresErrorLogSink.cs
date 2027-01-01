using System.Globalization;
using System.Text;
using System.Threading.Channels;
using Npgsql;
using Serilog.Core;
using Serilog.Events;

namespace YunCai.Modules.Diagnostics.Infrastructure
{
    /// <summary>
    /// 异常日志入库 sink：把 Error/Fatal 级日志批量写入 error_logs 表。
    ///
    /// Emit 只做渲染与入队（有界通道，满了丢弃新条目），落库在后台线程完成，
    /// 数据库抖动绝不反压请求线程；连接失败静默吞掉（日志旁路不能拖垮业务）。
    /// 请求上下文（路径 / 方法 / 用户 / TraceId）由 Program.cs 的 LogContext 中间件压入。
    /// </summary>
    public sealed class PostgresErrorLogSink : ILogEventSink, IDisposable
    {
        /// <summary>通道容量：按峰值错误速率留足缓冲，超出即丢（保业务优先）。</summary>
        private const int QueueCapacity = 10_000;
        private const int BatchSize = 200;
        private const int MessageMaxLength = 4000;
        private const int ExceptionMaxLength = 100_000;
        private const int PathMaxLength = 2048;

        private readonly Channel<Row> _channel = Channel.CreateBounded<Row>(new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });
        private readonly CancellationTokenSource _shutdown = new();
        private readonly Task _worker;

        public PostgresErrorLogSink(string connectionString)
        {
            _worker = Task.Run(() => ConsumeAsync(connectionString, _shutdown.Token));
        }

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Level < LogEventLevel.Error) return;

            try
            {
                var message = Truncate(logEvent.RenderMessage(CultureInfo.InvariantCulture), MessageMaxLength);
                var exception = logEvent.Exception?.ToString();
                _channel.Writer.TryWrite(new Row(
                    Guid.CreateVersion7(),
                    logEvent.Timestamp.UtcDateTime,
                    logEvent.Level.ToString(),
                    message,
                    exception is null ? null : Truncate(exception, ExceptionMaxLength),
                    Scalar(logEvent, "SourceContext"),
                    Scalar(logEvent, "RequestMethod"),
                    TruncateNullable(Scalar(logEvent, "RequestPath"), PathMaxLength),
                    TruncateNullable(Scalar(logEvent, "UserId"), 100),
                    TruncateNullable(Scalar(logEvent, "TraceId"), 64)));
            }
            catch (Exception ex)
            {
                // 渲染自身异常（如属性求值失败）：丢这一条，不影响调用方。
                Serilog.Debugging.SelfLog.WriteLine("PostgresErrorLogSink 渲染失败: {0}", ex);
            }
        }

        /// <summary>进程退出时 Log.CloseAndFlush 会调用：让消费循环自然排空（通道关闭后读完剩余条目即退出），
        /// 3 秒宽限不够再取消——旁路日志可丢，但不许卡住退出。</summary>
        public void Dispose()
        {
            _channel.Writer.TryComplete();
            try
            {
                _worker.Wait(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // 关闭超时：放弃剩余日志。
            }
            _shutdown.Cancel();
        }

        private async Task ConsumeAsync(string connectionString, CancellationToken cancellationToken)
        {
            var batch = new List<Row>(BatchSize);
            while (true)
            {
                batch.Clear();
                try
                {
                    if (!await _channel.Reader.WaitToReadAsync(cancellationToken)) break;
                    while (batch.Count < BatchSize && _channel.Reader.TryRead(out var row)) batch.Add(row);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (batch.Count == 0) continue;
                try
                {
                    await WriteBatchAsync(connectionString, batch, cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    // 入库失败（库不可达 / 表未迁移）：丢弃本批，继续消费后续；SelfLog 留诊断线索。
                    Serilog.Debugging.SelfLog.WriteLine("PostgresErrorLogSink 批量写入失败（丢弃 {0} 条）: {1}", batch.Count, ex);
                }
                catch
                {
                    break;
                }
            }

            // 关停排空：主循环因取消中断时，把已出队未写入与剩余条目补写掉。
            // 每批独立建连接：Npgsql 对已打开的连接再次 OpenAsync 会抛 InvalidOperationException，
            // 复用同一条连接会让第一批之后的每个批次都在 Open 处失败并被静默丢弃。
            while (true)
            {
                batch.Clear();
                while (batch.Count < BatchSize && _channel.Reader.TryRead(out var row)) batch.Add(row);
                if (batch.Count == 0) break;
                try
                {
                    await WriteBatchAsync(connectionString, batch, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    // 关停期失败：放弃剩余日志。
                    Serilog.Debugging.SelfLog.WriteLine("PostgresErrorLogSink 关停排空失败: {0}", ex);
                    break;
                }
            }
        }

        private static async Task WriteBatchAsync(string connectionString, List<Row> batch, CancellationToken cancellationToken)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            foreach (var row in batch)
            {
                await InsertAsync(connection, row, cancellationToken);
            }
        }

        private static async Task InsertAsync(NpgsqlConnection connection, Row row, CancellationToken cancellationToken)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO error_logs (id, logged_at, level, message, exception, source_context, request_method, request_path, user_id, trace_id)
                VALUES (@id, @loggedAt, @level, @message, @exception, @sourceContext, @requestMethod, @requestPath, @userId, @traceId)
                """;
            command.Parameters.Add(new NpgsqlParameter<Guid>("@id", row.Id));
            command.Parameters.Add(new NpgsqlParameter<DateTime>("@loggedAt", row.LoggedAt));
            command.Parameters.Add(new NpgsqlParameter<string>("@level", row.Level));
            command.Parameters.Add(new NpgsqlParameter<string>("@message", row.Message));
            command.Parameters.Add(new NpgsqlParameter("@exception", row.Exception ?? (object)DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("@sourceContext", row.SourceContext ?? (object)DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("@requestMethod", row.RequestMethod ?? (object)DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("@requestPath", row.RequestPath ?? (object)DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("@userId", row.UserId ?? (object)DBNull.Value));
            command.Parameters.Add(new NpgsqlParameter("@traceId", row.TraceId ?? (object)DBNull.Value));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        private static string? Scalar(LogEvent logEvent, string name)
            => logEvent.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: string text } ? text : null;

        private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

        private static string? TruncateNullable(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

        private sealed record Row(Guid Id, DateTime LoggedAt, string Level, string Message, string? Exception,
            string? SourceContext, string? RequestMethod, string? RequestPath, string? UserId, string? TraceId);
    }
}
