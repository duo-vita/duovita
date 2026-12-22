import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { renderWithProviders } from '../test/render';
import { PairInvitationPage } from './PairInvitationPage';

describe('PairInvitationPage', () => {
	let mock: MockApi;
	let uninstall: () => void;

	beforeEach(() => {
		const installed = installFetchMock();
		mock = installed.mock;
		uninstall = installed.uninstall;
		mock.loginAs('alice');
	});

	afterEach(() => uninstall());

	it('requires a password-style manual token and never derives it from the URL', async () => {
		const user = userEvent.setup();
		await renderWithProviders(
			<MemoryRouter initialEntries={['/pair-invitations/test-invitation?token=url-secret']}>
				<Routes>
					<Route path="/pair-invitations/:invitationId" element={<PairInvitationPage />} />
					<Route path="/chapters/:chapterId" element={<div>accepted chapter</div>} />
				</Routes>
			</MemoryRouter>,
			{ router: false }
		);

		const token = screen.getByLabelText('Одноразовый токен приглашения');
		expect(token).toHaveAttribute('type', 'password');
		expect(token).toHaveValue('');
		expect(token).toHaveAttribute('autocomplete', 'off');
		expect(window.location.href).not.toContain('entered-secret');

		await user.type(token, 'entered-secret');
		await user.click(screen.getByRole('checkbox', { name: 'Я подтверждаю, что мне исполнилось 18 лет.' }));
		await user.click(screen.getByRole('checkbox', { name: 'Я ознакомился(лась) с уведомлением о приватности синтетического демо.' }));
		await user.click(screen.getByRole('button', { name: 'Принять приглашение' }));

		await waitFor(() => expect(mock.calls.some((call) => call.url.includes('/pair-invitations/'))).toBe(true));
		const request = mock.calls.find((call) => call.url.includes('/pair-invitations/'));
		expect(request?.body).toEqual({
			token: 'entered-secret',
			adultConfirmed: true,
			privacyAcknowledged: true,
			privacyVersion: 'privacy-v1',
			locale: 'ru'
		});
		if (!request) throw new Error('invitation request missing');
		expect(request.url).toBe('/api/pair-invitations/test-invitation/accept');
		await waitFor(() => expect(screen.getByText('accepted chapter')).toBeInTheDocument());
		expect(window.location.href).not.toContain('entered-secret');
	});
});
