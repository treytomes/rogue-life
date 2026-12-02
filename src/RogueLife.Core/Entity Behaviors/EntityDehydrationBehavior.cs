using System.ComponentModel;

namespace RogueLife
{
    [DisplayName("Dehydrated")]
    class EntityDehydrationBehavior : EntityBehavior
    {
        public EntityDehydrationBehavior(Entity entity) : base(entity)
        {
        }

        internal override bool TryDecide(EntityDecisionContext context, out EntityIntent intent)
        {
            if (context.Self.Thirst >= NeedRules.LethalNeedThreshold)
            {
                intent = new EntityIntent(_entity, Dies: true);
                return true;
            }

            intent = EntityIntent.None(_entity);
            return false;
        }
    }
}
