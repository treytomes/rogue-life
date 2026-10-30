#nullable enable
using System.ComponentModel;
using System.Numerics;

namespace RogueLife
{
    /// <summary>Move toward a nearby female who is ready to reproduce.</summary>
    [DisplayName("Seeking mate")]
    class EntityMateAttractionBehavior : EntityBehavior
    {
        public EntityMateAttractionBehavior(Entity entity) : base(entity) { }

        internal override bool TryDecide(EntityDecisionContext context, out EntityIntent intent)
        {
            EntityStateSnapshot self = context.Self;
            if (self.EntityType != typeof(OinkEntity)
                || !self.IsAdult
                || self.IsDead
                || self.Hunger > ReproductionRules.MaximumNeed
                || self.Thirst > ReproductionRules.MaximumNeed
                || _entity.Gender != Gender.Male)
            {
                intent = EntityIntent.None(_entity);
                return false;
            }

            EntityStateSnapshot? target = null;
            double bestDistanceSquared = double.PositiveInfinity;
            foreach (EntityStateSnapshot candidate in context.World.Entities)
            {
                if (candidate.EntityType != typeof(OinkEntity)
                    || candidate.IsDead
                    || !candidate.IsAdult
                    || candidate.Id == self.Id
                    || !candidate.IsReproductionReady)
                {
                    continue;
                }

                if (candidate.Gender != Gender.Female)
                    continue;

                double dx = (double)candidate.Position.X - self.Position.X;
                double dy = (double)candidate.Position.Y - self.Position.Y;
                double distanceSquared = dx * dx + dy * dy;
                if (distanceSquared == 0)
                    continue;

                if (distanceSquared < bestDistanceSquared
                    || (distanceSquared == bestDistanceSquared && candidate.Id < target!.Id))
                {
                    target = candidate;
                    bestDistanceSquared = distanceSquared;
                }
            }

            if (target is EntityStateSnapshot female
                && TryNormalize(female.Position - self.Position, out Vector2 direction))
            {
                intent = new EntityIntent(_entity, MovingDirection: direction);
                return true;
            }

            intent = EntityIntent.None(_entity);
            return false;
        }
    }
}
