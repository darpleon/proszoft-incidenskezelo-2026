using RabbitMQ.Client;

namespace incidenskezelo_backend.Services;

public sealed class BrokerConnectionState
{
    private IConnection? _connection;

    public bool IsConnected => _connection?.IsOpen == true;

    public void Set(IConnection? connection) => _connection = connection;
}
