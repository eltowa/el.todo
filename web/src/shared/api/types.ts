export interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
  totalPages: number
}

export type WorkspaceRole = 'Owner' | 'Admin' | 'Member' | 'Guest'
export type TodoStatus = 'Pending' | 'InProgress' | 'Completed'
export type TodoPriority = 'Low' | 'Medium' | 'High' | 'Urgent'

export interface CurrentUser {
  id: string
  email: string
  displayName: string
  emailConfirmed: boolean
  timeZoneId: string
  locale: string
  mfaEnabled: boolean
  hasPassword: boolean
  status: string
}

export interface Profile {
  id: string
  email: string
  displayName: string
  avatarUrl: string | null
  emailConfirmed: boolean
  timeZoneId: string
  locale: string
  mfaEnabled: boolean
  hasPassword: boolean
  status: string
}

export interface Todo {
  id: string
  title: string
  description?: string | null
  priority: TodoPriority
  status: TodoStatus
  dueAt: string | null
  workspaceId: string | null
  categoryId: string | null
  projectId?: string | null
  milestoneId?: string | null
  cycleId?: string | null
  estimate?: number | null
  archivedAt?: string | null
  createdAt: string
  updatedAt: string
  version?: number
}

export interface Workspace {
  id: string
  name: string
  description: string | null
  status: 'Active' | 'Archived' | 'Deleted'
  myRole: WorkspaceRole
  memberCount: number
  createdAt: string
  updatedAt: string
  version: number
}

export interface WorkspaceAccess {
  role: WorkspaceRole
  customRoleId: string | null
  permissions: string[]
  grants: MemberGrant[]
}

export interface WorkspaceMember {
  userId: string
  displayName: string
  avatarUrl: string | null
  role: WorkspaceRole
  status: string
  joinedAt: string
  email: string | null
}

export interface Invitation {
  id: string
  email: string
  role: WorkspaceRole
  status: string
  expiresAt: string
  createdAt: string
}

export interface OrganizationItem {
  id: string
  name: string
  scope: 'Personal' | 'Workspace'
  workspaceId: string | null
  color: string | null
  createdAt: string
  updatedAt: string
  version: number
}

export interface Notification {
  id: string
  category: string
  title: string
  body: string
  linkPath: string | null
  isRead: boolean
  readAt: string | null
  createdAt: string
}

export interface NotificationPreference {
  category: string
  inAppEnabled: boolean
  emailEnabled: boolean
  mandatory: boolean
}

export interface Comment {
  id: string
  todoId: string
  author: { id: string; displayName: string }
  body: string
  mentions: string[]
  createdAt: string
  editedAt: string | null
}

export interface ActivityEntry {
  id: string
  type: string
  actor: { id: string | null; displayName: string }
  data: string
  occurredAt: string
}

export interface Subtask {
  id: string
  todoId: string
  title: string
  isCompleted: boolean
  completedAt: string | null
  sortOrder: number
  createdAt: string
  updatedAt: string
}

export interface Reminder {
  id: string
  recipientUserId: string
  kind: 'Absolute' | 'BeforeDue'
  offsetMinutes: number | null
  remindAt: string
  status: string
}

export interface Recurrence {
  id: string
  frequency: 'Daily' | 'Weekly' | 'Monthly' | 'Yearly'
  interval: number
  byWeekdays: number[] | null
  byMonthDay: number | null
  startLocal: string
  timeZoneId: string
  endsOn: string | null
  maxOccurrences: number | null
  generationPolicy: string
  status: string
  nextOccurrenceAt: string | null
  occurrencesGenerated: number
  version: number
}

export interface DashboardTotals {
  total: number
  completed: number
  pending: number
  overdue: number
}

export interface Dashboard {
  scope: string
  asOf: string
  timeZoneId: string
  totals: DashboardTotals
  dueToday: number
  completedThisWeek: number
}

export interface TrendPoint {
  date: string
  completed: number
  created: number
}

export interface TrendResponse {
  from: string
  to: string
  bucket: string
  points: TrendPoint[]
}

export interface MemberSummaryRow {
  userId: string
  displayName: string
  assigned: number
  completed: number
  overdue: number
}

export interface AdminUserRow {
  id: string
  email: string
  displayName: string
  status: string
  createdAt: string
}

export interface Session {
  id: string
  ipAddress: string | null
  userAgent: string | null
  isPersistent: boolean
  createdAt: string
  lastSeenAt: string
  expiresAt: string
  isCurrent: boolean
}

// --- Access control: custom roles, grants and effective permissions ---

export interface WorkspaceRoleDefinition {
  role: WorkspaceRole
  permissions: string[]
}

export interface WorkspaceCustomRole {
  id: string
  name: string
  description: string | null
  permissions: string[]
  isSystem: boolean
  version: number
}

export interface WorkspaceRoles {
  builtIn: WorkspaceRoleDefinition[]
  custom: WorkspaceCustomRole[]
}

export interface MemberGrant {
  permission: string
  effect: 'Grant' | 'Deny'
}

export interface MemberPermissions {
  userId: string
  role: WorkspaceRole
  customRoleId: string | null
  effectivePermissions: string[]
  grants: MemberGrant[]
}

// --- Planning: projects, milestones, cycles, relations, views, favorites ---

export type ProjectStatus = 'Planned' | 'Started' | 'Paused' | 'Completed' | 'Cancelled'
export type MilestoneStatus = 'Upcoming' | 'InProgress' | 'Completed'
export type TodoRelationType = 'Blocks' | 'BlockedBy' | 'RelatesTo' | 'Duplicates'
export type FavoriteEntityType = 'Workspace' | 'Project' | 'Cycle' | 'SavedView'

export interface Project {
  id: string
  workspaceId: string
  name: string
  description: string | null
  status: ProjectStatus
  leadUserId: string | null
  targetDate: string | null
  color: string | null
  todoCount: number
  completedCount: number
  createdAt: string
  updatedAt: string
  version: number
}

export interface Milestone {
  id: string
  projectId: string
  name: string
  description: string | null
  targetDate: string | null
  status: MilestoneStatus
  createdAt: string
  updatedAt: string
  version: number
}

export interface Cycle {
  id: string
  workspaceId: string
  name: string
  startsOn: string
  endsOn: string
  todoCount: number
  completedCount: number
  createdAt: string
  updatedAt: string
  version: number
}

export interface TodoRelation {
  id: string
  sourceTodoId: string
  targetTodoId: string
  type: TodoRelationType
  direction: 'outgoing' | 'incoming'
  createdAt: string
}

export interface SavedView {
  id: string
  workspaceId: string | null
  name: string
  filter: unknown
  createdAt: string
  updatedAt: string
  version: number
}

export interface Favorite {
  id: string
  entityType: FavoriteEntityType
  entityId: string
  createdAt: string
}

export interface TodoPlanning {
  id: string
  projectId: string | null
  milestoneId: string | null
  cycleId: string | null
  estimate: number | null
  updatedAt: string
  version: number
}
