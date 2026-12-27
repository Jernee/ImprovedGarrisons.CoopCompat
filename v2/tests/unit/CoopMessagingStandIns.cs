// Stand ins for Coop's two message interfaces, so the tests can send the real messages through protobuf.
namespace Common.Messaging;

public interface IMessage { }

public interface ICommand : IMessage { }
