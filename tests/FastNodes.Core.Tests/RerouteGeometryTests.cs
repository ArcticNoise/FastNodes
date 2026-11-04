using Xunit;


namespace FastNodes.Core.Tests
{
    public class RerouteGeometryTests
    {
        [Fact]
        public void Sockets_sit_on_the_pin_edges_halfway_down()
        {
            Assert.Equal(new Vec(0, RerouteGeometry.Height / 2), RerouteGeometry.InputCenter);
            Assert.Equal(new Vec(RerouteGeometry.Width, RerouteGeometry.Height / 2), RerouteGeometry.OutputCenter);
        }

        [Fact]
        public void Body_is_inside_the_bounds_and_centred()
        {
            var bounds = RerouteGeometry.Bounds;
            var body = RerouteGeometry.Body;
            Assert.True(body.X >= bounds.X && body.Y >= bounds.Y);
            Assert.True(body.X + body.Width <= bounds.Width && body.Y + body.Height <= bounds.Height);
            Assert.Equal(bounds.Width / 2, body.X + body.Width / 2, 9);
            Assert.Equal(bounds.Height / 2, body.Y + body.Height / 2, 9);
        }

        [Fact]
        public void Sockets_fit_the_pin_height_and_reach_the_body()
        {
            Assert.True(RerouteGeometry.SocketSize <= RerouteGeometry.Height);
            Assert.True(RerouteGeometry.SocketSize / 2 >= RerouteGeometry.BodyInsetX);
            Assert.True(RerouteGeometry.BodyCorner * 2 <= RerouteGeometry.Body.Height);
        }
    }
}
