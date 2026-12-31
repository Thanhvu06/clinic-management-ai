import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { MedicalChatWidget } from '../components/MedicalChatWidget';
import { ChatProvider } from '../contexts/ChatContext';

const state = vi.hoisted(() => ({ role: 'Patient' as string | null }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ identityVersion: 1, isAuthenticated: Boolean(state.role), user: state.role ? { userId: 'launcher', role: state.role } : null }) }));
vi.mock('../api/axiosClient', () => ({ default: { get: vi.fn(async () => ({ success: true, data: [] })), post: vi.fn(async () => ({ success: true, data: { message: 'Bạn mô tả triệu chứng nhé.' } })) } }));
vi.mock('../api/aiSuggestionApi', () => ({ getCopilotSuggestions: async () => ({ role: 'Patient', suggestions: [] }) }));

const original = window.matchMedia;
const viewport = (desktop: boolean) => { window.matchMedia = ((query: string) => ({ matches: query.includes('min-width: 1025px') && desktop, media: query, addEventListener: vi.fn(), removeEventListener: vi.fn(), addListener: vi.fn(), removeListener: vi.fn() })) as never; };
const mount = (route = '/') => render(<MemoryRouter initialEntries={[route]}><ChatProvider><MedicalChatWidget /></ChatProvider></MemoryRouter>);
const greeting = () => screen.queryByRole('region', { name: 'Lời chào của trợ lý' });

beforeEach(() => { state.role = 'Patient'; sessionStorage.clear(); localStorage.clear(); viewport(true); vi.useFakeTimers(); HTMLElement.prototype.scrollIntoView = vi.fn(); });
afterEach(() => { cleanup(); vi.useRealTimers(); window.matchMedia = original; });

it('greets once per session on a computer with three choices and closes itself after eight seconds', () => {
    mount();
    expect(greeting()).toBeInTheDocument();
    for (const name of ['Đặt lịch khám', 'Nên khám khoa nào', 'Liên hệ', 'Đóng lời chào']) expect(screen.getByRole('button', { name })).toBeInTheDocument();
    act(() => { vi.advanceTimersByTime(8000); });
    expect(greeting()).not.toBeInTheDocument();
    cleanup(); mount();
    expect(greeting()).not.toBeInTheDocument();
});

it('closes on scroll and on its own close button', () => {
    mount();
    window.scrollY = 200; fireEvent.scroll(window);
    expect(greeting()).not.toBeInTheDocument();
    cleanup(); sessionStorage.clear(); window.scrollY = 0; mount();
    fireEvent.click(screen.getByRole('button', { name: 'Đóng lời chào' }));
    expect(greeting()).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).toBeInTheDocument();
});

it('shows only the round button on a phone and on the assistant page nothing at all', () => {
    viewport(false); mount();
    expect(greeting()).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).toBeInTheDocument();
    cleanup(); viewport(true); mount('/tro-ly');
    expect(screen.queryByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).not.toBeInTheDocument();
});

it('offers the bubble on the public doctors page but not in the doctor workspace', () => {
    mount('/doctors');
    expect(screen.getByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).toBeInTheDocument();
    cleanup(); mount('/doctor/queue');
    expect(screen.queryByRole('button', { name: 'Mở Trợ lý ClinicCare AI' })).not.toBeInTheDocument();
});
