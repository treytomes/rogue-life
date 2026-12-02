using System.ComponentModel;

namespace RogueLife
{
    [DisplayName("Starving")]
    class EntityStarvationBehavior : EntityBehavior
    {
        public EntityStarvationBehavior(Entity entity) : base(entity)
        {
        }

        internal override bool TryDecide(EntityDecisionContext context, out EntityIntent intent)
        {
            if (context.Self.Hunger >= NeedRules.LethalNeedThreshold)
            {
                intent = new EntityIntent(_entity, Dies: true);
                return true;
            }

            intent = EntityIntent.None(_entity);
            return false;
        }
    }
}
