using System.Threading.Channels;
using Hotel_Management_System_Backend_dotNet.Entities;

namespace Hotel_Management_System_Backend_dotNet.Services.Logging
{
    public static class SystemLogQueue
    {
        private static readonly Channel<SystemLog> Channel = System.Threading.Channels.Channel.CreateBounded<SystemLog>(
            new BoundedChannelOptions(10000)
            {
                FullMode = BoundedChannelFullMode.DropOldest
            });

        public static ChannelWriter<SystemLog> Writer => Channel.Writer;
        public static ChannelReader<SystemLog> Reader => Channel.Reader;
    }
}
