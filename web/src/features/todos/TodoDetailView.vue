<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import Tabs from 'primevue/tabs'
import TabList from 'primevue/tablist'
import Tab from 'primevue/tab'
import TabPanels from 'primevue/tabpanels'
import TabPanel from 'primevue/tabpanel'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import Select from 'primevue/select'
import Checkbox from 'primevue/checkbox'
import Tag from 'primevue/tag'
import Message from 'primevue/message'
import DatePicker from 'primevue/datepicker'
import InputNumber from 'primevue/inputnumber'
import PageHeader from '@/shared/ui/PageHeader.vue'
import AsyncSection from '@/shared/ui/AsyncSection.vue'
import { messageFor } from '@/shared/api/problem'
import { useToast } from 'primevue/usetoast'
import {
  useCompleteTodoMutation,
  useDeleteTodoMutation,
  useReopenTodoMutation,
  useTodoQuery,
  useUpdateTodoMutation,
} from './queries'
import {
  useActivityQuery,
  useAddCommentMutation,
  useAssignTagMutation,
  useCommentsQuery,
  useCreateRecurrenceMutation,
  useCreateReminderMutation,
  useCreateSubtaskMutation,
  useDeleteCommentMutation,
  useDeleteReminderMutation,
  useDeleteSubtaskMutation,
  useRecurrenceQuery,
  useRemindersQuery,
  useRemoveTagMutation,
  useReorderSubtasksMutation,
  useStopRecurrenceMutation,
  useSubtasksQuery,
  useUnassignTodoMutation,
  useUpdateSubtaskMutation,
  useWatchTodoMutation,
  useAssignTodoMutation,
} from './detailQueries'
import { useWorkspaceMembersQuery } from '@/features/workspaces/queries'
import { useOrganizationListQuery } from '@/features/organization/queries'
import {
  useAddRelationMutation,
  useCyclesQuery,
  useMilestonesQuery,
  useProjectsQuery,
  useRemoveRelationMutation,
  useSetTodoPlanningMutation,
  useTodoRelationsQuery,
} from '@/features/planning/queries'
import type { TodoPriority, TodoRelationType, TodoStatus } from '@/shared/api/types'
import { formatDateTime } from '@/shared/i18n'

const props = defineProps<{ id: string }>()
const router = useRouter()
const toast = useToast()

const todo = useTodoQuery(props.id)
const workspaceId = computed(() => todo.data.value?.workspaceId ?? null)
const activeWorkspaceId = computed(() => workspaceId.value ?? '')

const subtasks = useSubtasksQuery(props.id)
const comments = useCommentsQuery(props.id)
const activity = useActivityQuery(props.id)
const reminders = useRemindersQuery(props.id)
const recurrence = useRecurrenceQuery(props.id)
const members = useWorkspaceMembersQuery(activeWorkspaceId, 1, 100)
const categories = useOrganizationListQuery('categories', workspaceId.value)
const tags = useOrganizationListQuery('tags', workspaceId.value)

const updateTodo = useUpdateTodoMutation()
const completeTodo = useCompleteTodoMutation()
const reopenTodo = useReopenTodoMutation()
const deleteTodo = useDeleteTodoMutation()

const createSubtask = useCreateSubtaskMutation(props.id)
const updateSubtask = useUpdateSubtaskMutation(props.id)
const deleteSubtask = useDeleteSubtaskMutation(props.id)
const reorderSubtasks = useReorderSubtasksMutation(props.id)

const addComment = useAddCommentMutation(props.id)
const deleteComment = useDeleteCommentMutation(props.id)

const watchTodo = useWatchTodoMutation(props.id)
const assignTodo = useAssignTodoMutation(props.id)
const unassignTodo = useUnassignTodoMutation(props.id)

const createRecurrence = useCreateRecurrenceMutation(props.id)
const stopRecurrence = useStopRecurrenceMutation(props.id)
const createReminder = useCreateReminderMutation(props.id)
const deleteReminder = useDeleteReminderMutation(props.id)

const assignTag = useAssignTagMutation(props.id)
const removeTag = useRemoveTagMutation(props.id)

const planningForm = reactive<{
  projectId: string | null
  milestoneId: string | null
  cycleId: string | null
  estimate: number | null
}>({ projectId: null, milestoneId: null, cycleId: null, estimate: null })

const planningProjectId = computed(() => planningForm.projectId ?? '')
const projects = useProjectsQuery(activeWorkspaceId)
const milestones = useMilestonesQuery(activeWorkspaceId, planningProjectId)
const cycles = useCyclesQuery(activeWorkspaceId)
const relations = useTodoRelationsQuery(props.id)
const setPlanning = useSetTodoPlanningMutation(props.id)
const addRelation = useAddRelationMutation(props.id)
const removeRelation = useRemoveRelationMutation(props.id)

const error = ref<string | null>(null)
const detailForm = reactive({
  title: '',
  description: '',
  priority: 'Medium' as TodoPriority,
  dueAt: null as Date | null,
  categoryId: null as string | null,
})
const newSubtask = ref('')
const newComment = reactive({ body: '', mentions: [] as string[] })
const reminderForm = reactive<{
  kind: 'Absolute' | 'BeforeDue'
  remindAt: Date | null
  offsetMinutes: number
  recipientUserId: string | null
}>({
  kind: 'BeforeDue',
  remindAt: null,
  offsetMinutes: 60,
  recipientUserId: null,
})
const recurrenceForm = reactive({
  frequency: 'Weekly' as 'Daily' | 'Weekly' | 'Monthly' | 'Yearly',
  interval: 1,
  byWeekdays: [1] as number[],
  timeZoneId: 'UTC',
})
const selectedTagId = ref<string | null>(null)

const relationForm = reactive<{ targetTodoId: string; type: TodoRelationType }>({
  targetTodoId: '',
  type: 'Blocks',
})
const relationTypes: TodoRelationType[] = ['Blocks', 'BlockedBy', 'RelatesTo', 'Duplicates']

const priorityOptions: TodoPriority[] = ['Low', 'Medium', 'High', 'Urgent']
const weekdayOptions = [
  { label: 'Mon', value: 1 },
  { label: 'Tue', value: 2 },
  { label: 'Wed', value: 3 },
  { label: 'Thu', value: 4 },
  { label: 'Fri', value: 5 },
  { label: 'Sat', value: 6 },
  { label: 'Sun', value: 7 },
]
const frequencyOptions = ['Daily', 'Weekly', 'Monthly', 'Yearly']

const subtaskItems = computed(() => subtasks.data.value ?? [])
const commentItems = computed(() => comments.data.value?.items ?? [])
const activityItems = computed(() => activity.data.value?.items ?? [])
const reminderItems = computed(() => reminders.data.value ?? [])
const memberItems = computed(() => members.data.value?.items ?? [])
const categoryItems = computed(() => categories.data.value?.items ?? [])
const tagItems = computed(() => tags.data.value?.items ?? [])
const mentionOptions = computed(() =>
  memberItems.value.map((m) => ({ label: m.displayName, value: m.userId })),
)
const projectOptions = computed(() =>
  (projects.data.value?.items ?? []).map((p) => ({ label: p.name, value: p.id })),
)
const milestoneOptions = computed(() =>
  (milestones.data.value ?? []).map((m) => ({ label: m.name, value: m.id })),
)
const cycleOptions = computed(() =>
  (cycles.data.value ?? []).map((c) => ({ label: c.name, value: c.id })),
)
const relationItems = computed(() => relations.data.value ?? [])

watch(
  () => todo.data.value,
  (value) => {
    if (!value) return
    detailForm.title = value.title
    detailForm.description = value.description ?? ''
    detailForm.priority = value.priority
    detailForm.dueAt = value.dueAt ? new Date(value.dueAt) : null
    detailForm.categoryId = value.categoryId
    planningForm.projectId = value.projectId ?? null
    planningForm.milestoneId = value.milestoneId ?? null
    planningForm.cycleId = value.cycleId ?? null
    planningForm.estimate = value.estimate ?? null
  },
  { immediate: true },
)

function reset(): void {
  error.value = null
}

async function run(action: () => Promise<unknown>, success: string): Promise<void> {
  reset()
  try {
    await action()
    toast.add({ severity: 'success', summary: success, life: 2000 })
  } catch (caught) {
    error.value = messageFor(caught)
  }
}

async function saveDetails(): Promise<void> {
  const version = todo.data.value?.version ?? 0
  await run(
    () =>
      updateTodo.mutateAsync({
        id: props.id,
        ifMatch: `W/"${version}"`,
        patch: {
          title: detailForm.title,
          description: detailForm.description || null,
          priority: detailForm.priority,
          dueAt: detailForm.dueAt ? detailForm.dueAt.toISOString() : null,
          categoryId: detailForm.categoryId,
        },
      }),
    'Todo saved',
  )
}

async function toggleComplete(): Promise<void> {
  const status: TodoStatus | undefined = todo.data.value?.status
  await run(
    () =>
      status === 'Completed'
        ? reopenTodo.mutateAsync(props.id)
        : completeTodo.mutateAsync(props.id),
    'Updated',
  )
}

async function removeTodo(): Promise<void> {
  await run(async () => {
    await deleteTodo.mutateAsync(props.id)
    await router.push({ name: 'todos' })
  }, 'Todo deleted')
}

async function addSubtask(): Promise<void> {
  if (!newSubtask.value.trim()) return
  await run(async () => {
    await createSubtask.mutateAsync(newSubtask.value.trim())
    newSubtask.value = ''
  }, 'Subtask added')
}

async function moveSubtask(index: number, direction: -1 | 1): Promise<void> {
  const ids = subtaskItems.value.map((s) => s.id)
  const target = index + direction
  if (target < 0 || target >= ids.length) return
  const [moved] = ids.splice(index, 1)
  ids.splice(target, 0, moved)
  await run(() => reorderSubtasks.mutateAsync(ids), 'Subtasks reordered')
}

async function submitComment(): Promise<void> {
  if (!newComment.body.trim()) return
  await run(async () => {
    await addComment.mutateAsync({
      body: newComment.body.trim(),
      mentionedUserIds: newComment.mentions,
    })
    newComment.body = ''
    newComment.mentions = []
  }, 'Comment added')
}

async function addReminder(): Promise<void> {
  await run(
    () =>
      createReminder.mutateAsync({
        kind: reminderForm.kind,
        remindAt:
          reminderForm.kind === 'Absolute' && reminderForm.remindAt
            ? reminderForm.remindAt.toISOString()
            : null,
        offsetMinutes: reminderForm.kind === 'BeforeDue' ? reminderForm.offsetMinutes : null,
        recipientUserId: reminderForm.recipientUserId,
      }),
    'Reminder added',
  )
}

async function startRecurrence(): Promise<void> {
  await run(
    () =>
      createRecurrence.mutateAsync({
        frequency: recurrenceForm.frequency,
        interval: recurrenceForm.interval,
        byWeekdays: recurrenceForm.frequency === 'Weekly' ? recurrenceForm.byWeekdays : null,
        byMonthDay: null,
        startLocal: new Date().toISOString().slice(0, 19),
        timeZoneId: recurrenceForm.timeZoneId,
        endsOn: null,
        maxOccurrences: null,
        generationPolicy: 'OnSchedule',
      }),
    'Recurrence created',
  )
}

async function addTag(): Promise<void> {
  if (!selectedTagId.value) return
  await run(async () => {
    await assignTag.mutateAsync(selectedTagId.value as string)
    selectedTagId.value = null
  }, 'Tag assigned')
}

async function savePlanning(): Promise<void> {
  await run(
    () =>
      setPlanning.mutateAsync({
        projectId: planningForm.projectId,
        milestoneId: planningForm.milestoneId,
        cycleId: planningForm.cycleId,
        estimate: planningForm.estimate,
      }),
    'Planning saved',
  )
}

async function submitRelation(): Promise<void> {
  if (!relationForm.targetTodoId.trim()) return
  await run(async () => {
    await addRelation.mutateAsync({
      targetTodoId: relationForm.targetTodoId.trim(),
      type: relationForm.type,
    })
    relationForm.targetTodoId = ''
  }, 'Relation added')
}

async function removeRelationAction(relationId: string): Promise<void> {
  await run(() => removeRelation.mutateAsync(relationId), 'Relation removed')
}
</script>

<template>
  <div class="page">
    <AsyncSection :loading="todo.isPending.value" :error="todo.error.value" @retry="todo.refetch()">
      <PageHeader :title="todo.data.value?.title ?? 'Todo'">
        <template #actions>
          <Tag :value="todo.data.value?.status ?? ''" />
          <Tag :value="todo.data.value?.priority ?? ''" />
          <Button
            label="Back"
            icon="pi pi-arrow-left"
            text
            @click="router.push({ name: 'todos' })"
          />
        </template>
      </PageHeader>

      <Message v-if="error" severity="error" :closable="false">{{ error }}</Message>

      <div class="row actions">
        <Button
          :label="todo.data.value?.status === 'Completed' ? 'Reopen' : 'Complete'"
          :icon="todo.data.value?.status === 'Completed' ? 'pi pi-undo' : 'pi pi-check'"
          @click="toggleComplete"
        />
        <Button
          label="Watch"
          icon="pi pi-eye"
          outlined
          @click="run(() => watchTodo.mutateAsync(true), 'Watching')"
        />
        <Button
          label="Unwatch"
          icon="pi pi-eye-slash"
          outlined
          @click="run(() => watchTodo.mutateAsync(false), 'Not watching')"
        />
        <Button label="Delete" icon="pi pi-trash" severity="danger" outlined @click="removeTodo" />
      </div>

      <Tabs value="details">
        <TabList>
          <Tab value="details">Details</Tab>
          <Tab value="subtasks">Subtasks</Tab>
          <Tab value="comments">Comments</Tab>
          <Tab value="activity">Activity</Tab>
          <Tab value="schedule">Schedule</Tab>
          <Tab value="people">People</Tab>
          <Tab value="tags">Tags</Tab>
          <Tab value="planning">Planning</Tab>
        </TabList>
        <TabPanels>
          <TabPanel value="details">
            <div class="card panel">
              <label class="field"
                ><span>Title</span><InputText v-model="detailForm.title" maxlength="200"
              /></label>
              <label class="field"
                ><span>Description</span
                ><Textarea v-model="detailForm.description" rows="4" maxlength="10000"
              /></label>
              <label class="field"
                ><span>Priority</span
                ><Select v-model="detailForm.priority" :options="priorityOptions"
              /></label>
              <label class="field"
                ><span>Due date</span><DatePicker v-model="detailForm.dueAt" show-time
              /></label>
              <label class="field">
                <span>Category</span>
                <Select
                  v-model="detailForm.categoryId"
                  :options="categoryItems"
                  option-label="name"
                  option-value="id"
                  show-clear
                  placeholder="None"
                />
              </label>
              <div>
                <Button label="Save" :loading="updateTodo.isPending.value" @click="saveDetails" />
              </div>
            </div>
          </TabPanel>

          <TabPanel value="subtasks">
            <div class="card panel">
              <div class="row">
                <InputText
                  v-model="newSubtask"
                  placeholder="New subtask"
                  maxlength="200"
                  @keyup.enter="addSubtask"
                />
                <Button
                  label="Add"
                  icon="pi pi-plus"
                  :loading="createSubtask.isPending.value"
                  @click="addSubtask"
                />
              </div>
              <AsyncSection
                :loading="subtasks.isPending.value"
                :error="subtasks.error.value"
                :empty="subtaskItems.length === 0"
                empty-title="No subtasks"
                @retry="subtasks.refetch()"
              >
                <ul class="list">
                  <li v-for="(subtask, index) in subtaskItems" :key="subtask.id" class="list__row">
                    <Checkbox
                      :model-value="subtask.isCompleted"
                      binary
                      @update:model-value="
                        (v: boolean) =>
                          updateSubtask.mutateAsync({ id: subtask.id, isCompleted: v })
                      "
                    />
                    <span :class="{ done: subtask.isCompleted }">{{ subtask.title }}</span>
                    <div class="row">
                      <Button
                        icon="pi pi-arrow-up"
                        text
                        rounded
                        aria-label="Move up"
                        :disabled="index === 0"
                        @click="moveSubtask(index, -1)"
                      />
                      <Button
                        icon="pi pi-arrow-down"
                        text
                        rounded
                        aria-label="Move down"
                        :disabled="index === subtaskItems.length - 1"
                        @click="moveSubtask(index, 1)"
                      />
                      <Button
                        icon="pi pi-trash"
                        text
                        rounded
                        severity="danger"
                        aria-label="Delete subtask"
                        @click="deleteSubtask.mutateAsync(subtask.id)"
                      />
                    </div>
                  </li>
                </ul>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="comments">
            <div class="card panel">
              <label class="field"
                ><span>Add a comment</span
                ><Textarea v-model="newComment.body" rows="3" maxlength="5000"
              /></label>
              <label class="field">
                <span>Mentions</span>
                <Select
                  v-model="newComment.mentions"
                  :options="mentionOptions"
                  option-label="label"
                  option-value="value"
                  multiple
                  filter
                  placeholder="Mention members"
                />
              </label>
              <div>
                <Button
                  label="Comment"
                  icon="pi pi-send"
                  :loading="addComment.isPending.value"
                  @click="submitComment"
                />
              </div>
              <AsyncSection
                :loading="comments.isPending.value"
                :error="comments.error.value"
                :empty="commentItems.length === 0"
                empty-title="No comments"
                @retry="comments.refetch()"
              >
                <ul class="comments">
                  <li v-for="comment in commentItems" :key="comment.id" class="comment">
                    <div class="comment__head">
                      <strong>{{ comment.author.displayName }}</strong>
                      <span class="subtle">{{ formatDateTime(comment.createdAt) }}</span>
                    </div>
                    <p>{{ comment.body }}</p>
                    <Button
                      label="Delete"
                      text
                      severity="danger"
                      size="small"
                      @click="deleteComment.mutateAsync(comment.id)"
                    />
                  </li>
                </ul>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="activity">
            <div class="card panel">
              <AsyncSection
                :loading="activity.isPending.value"
                :error="activity.error.value"
                :empty="activityItems.length === 0"
                empty-title="No activity"
                @retry="activity.refetch()"
              >
                <ul class="activity">
                  <li v-for="entry in activityItems" :key="entry.id">
                    <Tag :value="entry.type" />
                    <span>{{ entry.actor.displayName }}</span>
                    <span class="subtle">{{ formatDateTime(entry.occurredAt) }}</span>
                  </li>
                </ul>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="schedule">
            <div class="stack">
              <div class="card panel">
                <h2>Recurrence</h2>
                <template v-if="recurrence.data.value">
                  <p class="muted">
                    {{ recurrence.data.value.frequency }} every
                    {{ recurrence.data.value.interval }} — {{ recurrence.data.value.status }}
                  </p>
                  <div class="row">
                    <Button
                      label="Pause"
                      outlined
                      @click="run(() => stopRecurrence.mutateAsync('Pause'), 'Paused')"
                    />
                    <Button
                      label="End"
                      outlined
                      severity="danger"
                      @click="run(() => stopRecurrence.mutateAsync('End'), 'Ended')"
                    />
                  </div>
                </template>
                <template v-else>
                  <div class="row">
                    <Select
                      v-model="recurrenceForm.frequency"
                      :options="frequencyOptions"
                      aria-label="Frequency"
                    />
                    <InputNumber
                      v-model="recurrenceForm.interval"
                      :min="1"
                      :max="365"
                      show-buttons
                      aria-label="Interval"
                    />
                    <Select
                      v-if="recurrenceForm.frequency === 'Weekly'"
                      v-model="recurrenceForm.byWeekdays"
                      :options="weekdayOptions"
                      option-label="label"
                      option-value="value"
                      multiple
                      aria-label="Weekdays"
                    />
                    <InputText
                      v-model="recurrenceForm.timeZoneId"
                      placeholder="UTC"
                      aria-label="Time zone"
                    />
                    <Button
                      label="Create"
                      :loading="createRecurrence.isPending.value"
                      @click="startRecurrence"
                    />
                  </div>
                </template>
              </div>

              <div class="card panel">
                <h2>Reminders</h2>
                <div class="row">
                  <Select
                    v-model="reminderForm.kind"
                    :options="['BeforeDue', 'Absolute']"
                    aria-label="Reminder kind"
                  />
                  <InputNumber
                    v-if="reminderForm.kind === 'BeforeDue'"
                    v-model="reminderForm.offsetMinutes"
                    :min="1"
                    :max="40320"
                    show-buttons
                    aria-label="Minutes before due"
                  />
                  <DatePicker v-else v-model="reminderForm.remindAt" show-time />
                  <Button
                    label="Add reminder"
                    :loading="createReminder.isPending.value"
                    @click="addReminder"
                  />
                </div>
                <AsyncSection
                  :loading="reminders.isPending.value"
                  :error="reminders.error.value"
                  :empty="reminderItems.length === 0"
                  empty-title="No reminders"
                  @retry="reminders.refetch()"
                >
                  <ul class="list">
                    <li v-for="reminder in reminderItems" :key="reminder.id" class="list__row">
                      <span>{{ reminder.kind }} — {{ formatDateTime(reminder.remindAt) }}</span>
                      <Tag :value="reminder.status" />
                      <Button
                        icon="pi pi-trash"
                        text
                        rounded
                        severity="danger"
                        aria-label="Delete reminder"
                        @click="deleteReminder.mutateAsync(reminder.id)"
                      />
                    </li>
                  </ul>
                </AsyncSection>
              </div>
            </div>
          </TabPanel>

          <TabPanel value="people">
            <div class="card panel">
              <h2>Assignees</h2>
              <p class="muted">Assign an active workspace member to this todo.</p>
              <AsyncSection
                :loading="members.isPending.value"
                :error="members.error.value"
                :empty="memberItems.length === 0"
                empty-title="No members"
                @retry="members.refetch()"
              >
                <ul class="list">
                  <li v-for="member in memberItems" :key="member.userId" class="list__row">
                    <span>{{ member.displayName }} <Tag :value="member.role" /></span>
                    <div class="row">
                      <Button
                        label="Assign"
                        text
                        size="small"
                        @click="run(() => assignTodo.mutateAsync(member.userId), 'Assigned')"
                      />
                      <Button
                        label="Unassign"
                        text
                        size="small"
                        severity="danger"
                        @click="run(() => unassignTodo.mutateAsync(member.userId), 'Unassigned')"
                      />
                    </div>
                  </li>
                </ul>
              </AsyncSection>
            </div>
          </TabPanel>

          <TabPanel value="tags">
            <div class="card panel">
              <h2>Tags</h2>
              <div class="row">
                <Select
                  v-model="selectedTagId"
                  :options="tagItems"
                  option-label="name"
                  option-value="id"
                  placeholder="Choose a tag"
                />
                <Button
                  label="Assign tag"
                  :disabled="!selectedTagId"
                  :loading="assignTag.isPending.value"
                  @click="addTag"
                />
              </div>
              <ul class="list">
                <li v-for="tag in tagItems" :key="tag.id" class="list__row">
                  <span>{{ tag.name }}</span>
                  <Button
                    label="Remove"
                    text
                    severity="danger"
                    size="small"
                    @click="run(() => removeTag.mutateAsync(tag.id), 'Tag removed')"
                  />
                </li>
              </ul>
            </div>
          </TabPanel>

          <TabPanel value="planning">
            <div class="stack">
              <div class="card panel">
                <h2>Project &amp; cycle</h2>
                <p v-if="!workspaceId" class="muted">
                  Projects, milestones and cycles apply to workspace todos only.
                </p>
                <template v-else>
                  <label class="field">
                    <span>Project</span>
                    <Select
                      v-model="planningForm.projectId"
                      :options="projectOptions"
                      option-label="label"
                      option-value="value"
                      show-clear
                      placeholder="None"
                      @change="planningForm.milestoneId = null"
                    />
                  </label>
                  <label class="field">
                    <span>Milestone</span>
                    <Select
                      v-model="planningForm.milestoneId"
                      :options="milestoneOptions"
                      option-label="label"
                      option-value="value"
                      :disabled="!planningForm.projectId"
                      show-clear
                      placeholder="None"
                    />
                  </label>
                  <label class="field">
                    <span>Cycle</span>
                    <Select
                      v-model="planningForm.cycleId"
                      :options="cycleOptions"
                      option-label="label"
                      option-value="value"
                      show-clear
                      placeholder="None"
                    />
                  </label>
                  <label class="field">
                    <span>Estimate</span>
                    <InputNumber
                      v-model="planningForm.estimate"
                      :min="0"
                      :max="100"
                      show-buttons
                      placeholder="Unestimated"
                    />
                  </label>
                  <div>
                    <Button
                      label="Save planning"
                      :loading="setPlanning.isPending.value"
                      @click="savePlanning"
                    />
                  </div>
                </template>
              </div>

              <div class="card panel">
                <h2>Relations</h2>
                <div class="row">
                  <Select
                    v-model="relationForm.type"
                    :options="relationTypes"
                    aria-label="Relation type"
                  />
                  <InputText
                    v-model="relationForm.targetTodoId"
                    placeholder="Target todo id"
                    aria-label="Target todo id"
                  />
                  <Button
                    label="Add relation"
                    :loading="addRelation.isPending.value"
                    @click="submitRelation"
                  />
                </div>
                <AsyncSection
                  :loading="relations.isPending.value"
                  :error="relations.error.value"
                  :empty="relationItems.length === 0"
                  empty-title="No relations"
                  @retry="relations.refetch()"
                >
                  <ul class="list">
                    <li v-for="relation in relationItems" :key="relation.id" class="list__row">
                      <span
                        ><Tag :value="relation.type" />
                        <span class="subtle">{{ relation.direction }}</span></span
                      >
                      <code class="subtle">{{
                        relation.sourceTodoId === props.id
                          ? relation.targetTodoId
                          : relation.sourceTodoId
                      }}</code>
                      <Button
                        icon="pi pi-trash"
                        text
                        rounded
                        severity="danger"
                        aria-label="Remove relation"
                        @click="removeRelationAction(relation.id)"
                      />
                    </li>
                  </ul>
                </AsyncSection>
              </div>
            </div>
          </TabPanel>
        </TabPanels>
      </Tabs>
    </AsyncSection>
  </div>
</template>
<style scoped>
.panel {
  padding: var(--space-5);
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}

.actions {
  flex-wrap: wrap;
}

.field {
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
  font-size: var(--font-size-sm);
  font-weight: var(--font-weight-medium);
}

.list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--space-2);
}

.list__row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--space-3);
  padding: var(--space-2) 0;
  border-bottom: 1px solid var(--color-border);
}

.done {
  text-decoration: line-through;
  color: var(--color-text-muted);
}

.comments,
.activity {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--space-4);
}

.comment__head {
  display: flex;
  justify-content: space-between;
  gap: var(--space-3);
}

.activity li {
  display: flex;
  align-items: center;
  gap: var(--space-3);
}
</style>
