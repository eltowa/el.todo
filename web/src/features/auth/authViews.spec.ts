import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountView, stubApi } from '@/test/harness'
import LoginView from './LoginView.vue'
import RegisterView from './RegisterView.vue'
import ForgotPasswordView from './ForgotPasswordView.vue'
import ResetPasswordView from './ResetPasswordView.vue'
import ConfirmEmailView from './ConfirmEmailView.vue'

afterEach(() => {
  vi.restoreAllMocks()
})

describe('auth views', () => {
  it('renders the sign-in form', async () => {
    stubApi()
    const wrapper = await mountView(LoginView, { initialRoute: '/login' })
    await flushPromises()
    expect(wrapper.text()).toContain('Sign in')
  })

  it('renders the registration form', async () => {
    stubApi()
    const wrapper = await mountView(RegisterView, { initialRoute: '/register' })
    await flushPromises()
    expect(wrapper.text()).toContain('Create your account')
  })

  it('renders the forgot-password form', async () => {
    stubApi()
    const wrapper = await mountView(ForgotPasswordView, { initialRoute: '/forgot-password' })
    await flushPromises()
    expect(wrapper.text()).toContain('Reset your password')
  })

  it('renders the reset-password form', async () => {
    stubApi()
    const wrapper = await mountView(ResetPasswordView, { initialRoute: '/reset-password' })
    await flushPromises()
    expect(wrapper.text()).toContain('Choose a new password')
  })

  it('renders the confirm-email page', async () => {
    stubApi()
    const wrapper = await mountView(ConfirmEmailView, { initialRoute: '/confirm-email' })
    await flushPromises()
    expect(wrapper.text()).toContain('Email confirmation')
  })
})
