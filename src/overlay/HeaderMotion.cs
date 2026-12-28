using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CodexInputUsage
{
    internal sealed partial class DetailPopoverForm
    {
        private readonly Timer _motion = new Timer { Interval = 50 };
        private readonly Random _dice = new Random();
        private Rectangle _lane, _petBounds;
        private float _petX, _destination;
        private double _phase, _pause, _idle, _reaction, _shy;
        private int _direction;
        private Point _pointer;
        private enum Pose { Hop, Spin, Squash, Tool }
        private Pose _pose;

        private void ResetMotion()
        {
            _idle = _pause = _shy = 0;
            _petX = _destination = 0;
            React(Pose.Hop);
        }

        private void React(Pose pose)
        {
            _pose = pose;
            _reaction = .75;
            _idle = 0;
        }

        private void TrackMotion(SessionMetricsSnapshot next)
        {
            if (!Visible || next == null) return;
            if (next.ThreadId != _snapshot.ThreadId) { ResetMotion(); return; }
            var turn = next.LatestTurn;
            var old = _snapshot.LatestTurn;
            if (turn != null && turn.AfterCompaction.HasValue &&
                (old == null || old.TurnId != turn.TurnId || turn.AfterCompaction != old.AfterCompaction))
                React(Pose.Squash);
            else if (next.IsStreaming != _snapshot.IsStreaming &&
                (next.IsStreaming || (turn != null && turn.Complete)))
                React(Pose.Hop);
            else if (next.IsStreaming && turn != null && turn.Timing != null &&
                turn.Timing.ToolSpans != null && turn.Timing.ToolSpans.Count >
                (old == null || old.TurnId != turn.TurnId || old.Timing == null ||
                 old.Timing.ToolSpans == null ? 0 : old.Timing.ToolSpans.Count))
                React(Pose.Tool);
        }

        private void SetLane(int badgeRight, int pinLeft)
        {
            int left = Math.Max(badgeRight + 5, pinLeft - 138);
            _lane = pinLeft - left < 36 ? Rectangle.Empty : Rectangle.FromLTRB(left, 7, pinLeft - 4, 35);
            if (_lane.IsEmpty) { _petBounds = Rectangle.Empty; return; }
            if (_petX == 0) _petX = _lane.Right - 25;
            _petX = Math.Max(_lane.Left + 15, Math.Min(_lane.Right - 15, _petX));
            _destination = Math.Max(_lane.Left + 15, Math.Min(_lane.Right - 15, _destination));
        }

        private Rectangle MotionPixels()
        {
            return Rectangle.FromLTRB(OverlayDpi.Pixels(_lane.Left, _dpiScale), OverlayDpi.Pixels(_lane.Top, _dpiScale),
                OverlayDpi.Pixels(_lane.Right, _dpiScale), OverlayDpi.Pixels(_lane.Bottom, _dpiScale));
        }

        private void PetClick()
        {
            React((Pose)_dice.Next(3));
            _destination = _petX;
            _pause = 1;
            _shy = 1.5;
        }

        private void AdvanceMotion(object sender, EventArgs args)
        {
            if (!Visible || _lane.IsEmpty) return;
            double dt = _motion.Interval / 1000.0;
            _phase += dt;
            _reaction -= dt;
            _shy -= dt;
            _pause -= dt;
            Point mouse = OverlayDpi.ToLogical(PointToClient(MousePosition), _dpiScale);
            bool near = _lane.Contains(mouse) && Math.Abs(mouse.X - _petX) < 33;
            if (near && mouse != _pointer && _shy <= 0 && Math.Abs(mouse.X - _pointer.X) < 18)
            {
                _destination = mouse.X < _lane.Left + _lane.Width / 2 ? _lane.Right - 15 : _lane.Left + 15;
                _shy = 1.3;
            }
            _pointer = mouse;
            _idle = near || _snapshot.IsStreaming ? 0 : _idle + dt;
            bool fast = _snapshot.IsStreaming && !_snapshot.TpsIsHeld && _snapshot.DisplayTps > 45;
            float speed = _shy > .6 || fast ? 95 : 34;
            float delta = _destination - _petX;
            _direction = _idle > 21 || Math.Abs(delta) < 1 ? 0 : Math.Sign(delta);
            if (_direction != 0)
            {
                _petX += _direction * Math.Min(Math.Abs(delta), speed * (float)dt);
                _pause = fast ? .15 : 1.2 + _dice.NextDouble() * 3;
            }
            else if (_pause <= 0 && _idle <= 21)
            {
                _destination = _petX < _lane.Left + _lane.Width / 2 ? _lane.Right - 15 : _lane.Left + 15;
                _pause = 2;
            }
            _motion.Interval = _idle > 21 ? 150 : 50;
            Invalidate(MotionPixels());
        }

        private void PaintMotion(Graphics g)
        {
            if (_lane.IsEmpty) return;
            var saved = g.Save();
            Rectangle pixels = MotionPixels();
            g.SetClip(pixels, CombineMode.Intersect);
            using (var bg = new SolidBrush(_palette.CardBg)) g.FillRectangle(bg, pixels);
            g.ScaleTransform(_dpiScale, _dpiScale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool sleeping = _idle > 21;
            float pulse = (float)Math.Sin(_phase * 3);
            float action = _reaction > 0 ? (float)Math.Sin(Math.PI * _reaction / .75) : 0;
            float step = _direction == 0 ? 0 : (float)Math.Abs(Math.Sin(_phase * 9));
            float jump = _pose == Pose.Hop ? action * 3.2f : 0;
            float squash = sleeping ? .27f : _pose == Pose.Squash ? action * .43f : 0;
            float y = 22.3f - Math.Max(jump, step * 1.7f) + squash * 9;
            _petBounds = new Rectangle((int)_petX - 12, (int)y - 12, 25, 25);
            using (var shadow = new SolidBrush(Color.FromArgb(45, 75, 96, 155)))
                g.FillEllipse(shadow, _petX - 8 + jump / 2, 31, 16 - jump, 2.5f);
            g.TranslateTransform(_petX, y);
            g.RotateTransform(_pose == Pose.Spin && _reaction > 0 ? (float)(360 * _reaction / .75)
                : _direction * step * 10 + pulse * 3);
            g.ScaleTransform(1 + squash * .35f, 1 - squash + pulse * .035f);
            float look = Math.Max(-1, Math.Min(1, (_pointer.X - _petX) / 20));
            DrawCloud(g, _lane.Contains(_pointer) ? look : _direction, sleeping || (_phase + 1) % 3.65 < .13);
            g.Restore(saved);
            if (sleeping || (_reaction > 0 && _pose == Pose.Tool) || (_snapshot.IsStreaming && _direction == 0))
            {
                saved = g.Save();
                g.SetClip(pixels, CombineMode.Intersect);
                g.ScaleTransform(_dpiScale, _dpiScale);
                float x = _petX + 21 < _lane.Right ? _petX + 10 : _petX - 21;
                using (var ink = new SolidBrush(_palette.AccentBlue))
                using (var pen = new Pen(ink, 1.6f))
                {
                    if (sleeping)
                        g.DrawLines(pen, new [] { new PointF(x,11+pulse),new PointF(x+5,11+pulse),
                            new PointF(x,16+pulse),new PointF(x+5,16+pulse) });
                    else if (_reaction > 0 && _pose == Pose.Tool)
                    {
                        g.DrawLine(pen,x,19,x+5,14);
                        g.DrawArc(pen,x+3,9,6,6,-10,280);
                    }
                    else for (int i=0; i<3; i++) g.FillEllipse(ink,x+i*3,12+(float)Math.Sin(_phase*7+i),2,2);
                }
                g.Restore(saved);
            }
        }

        // Six rounded lobes and a cool rim, drawn in logical pixels at the host DPI.
        private static void DrawCloud(Graphics g, float look, bool blink)
        {
            using (var shape = new GraphicsPath())
            {
                shape.AddBezier(-6,-6,-5,-11,0,-13,3,-9);
                shape.AddBezier(3,-9,8,-10,10,-6,9,-2);
                shape.AddBezier(9,-2,13,1,11,6,7,7);
                shape.AddBezier(7,7,5,12,1,12,-2,9);
                shape.AddBezier(-2,9,-7,11,-10,7,-9,3);
                shape.AddBezier(-9,3,-13,0,-11,-5,-6,-6);
                shape.CloseFigure();
                using (var fill = new PathGradientBrush(shape))
                using (var edge = new Pen(Color.FromArgb(177,190,222), .8f))
                {
                    fill.CenterPoint = new PointF(-4,-5);
                    fill.CenterColor = Color.White;
                    fill.SurroundColors = new [] { Color.FromArgb(204,213,237) };
                    fill.FocusScales = new PointF(.24f,.24f);
                    g.FillPath(fill, shape);
                    g.DrawPath(edge, shape);
                }
            }
            using (var ink = new SolidBrush(Color.FromArgb(23,26,38)))
            using (var light = new SolidBrush(Color.White))
                for (int i = -1; i <= 1; i += 2)
                {
                    float x = look * 1.65f + i * 2.6f;
                    g.FillEllipse(ink,x-1.25f,blink ? -1 : -3,2.5f,blink ? .9f : 4);
                    if (!blink) g.FillEllipse(light,x-.68f,-2.55f,.75f,.8f);
                }
        }
    }
}
