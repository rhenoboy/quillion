// Quillion plugin: Planner. A to-do list with a day and a time, and a small reminder when a task is due.
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionPlanner
{
    public partial class PlannerPlugin : KitPlugin
    {
        public override void Start() { LoadPage("planner"); WirePlanner(); }
        public override void Show(string id, StackPanel body)
        {
            var old = page.Parent as Panel; if (old != null) old.Children.Remove(page);
            body.Children.Add(page); BuildPlanDays(); RenderPlanner();
        }
        public override void Closing() { if (planTimer != null) planTimer.Stop(); }
        public override void Test(System.Action<string, bool> ok)
        {
            ok("planner: its page is there", E<Button>("PlAdd") != null && E<WrapPanel>("PlDays").Children.Count >= 7);
            planMade = System.DateTime.Today.AddDays(-1); planDay = planMade; PlanNewDay(System.DateTime.Today);
            ok("planner: after midnight Today is the new day", planDay == System.DateTime.Today && planMade == System.DateTime.Today);
        }
    }
}
