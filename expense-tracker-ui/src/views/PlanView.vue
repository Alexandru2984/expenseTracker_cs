<script setup>
import { inject, ref } from 'vue'
import { toast } from '../lib/toast.js'
import BudgetPanel from '../components/BudgetPanel.vue'
import GoalsPanel from '../components/GoalsPanel.vue'
import PlanningPanel from '../components/PlanningPanel.vue'

const { summary, insights, reviewing, reviewSubscription, revision } = inject('workspace')
const draft = ref(null)
</script>

<template>
  <h1>Planificare</h1>
  <div class="mt-8 space-y-16">
    <BudgetPanel :refresh-key="revision" :categories="insights?.byCategory ?? []" @toast="toast" />
    <PlanningPanel :data="insights" :reviewing="reviewing" :active="summary?.activeSubscriptions ?? 0" @review="reviewSubscription" @goal-plan="draft = $event" />
    <GoalsPanel :suggestion="draft" @toast="toast" />
  </div>
</template>
